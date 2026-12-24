// Machitan feedback endpoint. Receives JSON from the app, emails it to Sam.
// Deploy: Cloudflare Workers. Secrets: RESEND_API_KEY, FEEDBACK_TO, FEEDBACK_FROM.
// KV binding RATE_LIMIT for throttling. Required: without it no limits apply, and each request logs a warning.
//
// Limits, so spam cannot burn the Resend quota (100/day free):
// - 5 per IP per clock hour
// - 10 per IP per UTC day, so one spammer can take at most 10 of the 80
// - 80 total per UTC day
// Only emails actually sent are counted. KV counts are eventually
// consistent, so a sudden flood can slip a little past a cap; exact
// counting would need a Durable Object.

const MAX_MESSAGE = 10000;
const MAX_LOG = 200000;
// The whole JSON body. The log is escaped in JSON (paths double their backslashes), so this is well above MAX_LOG.
const MAX_BODY = 1000000;
const PER_IP_HOUR = 5;
const PER_IP_DAY = 10;
const TOTAL_DAY = 80;

async function count(kv, key) {
  // Errors are not hidden here: the limit check fails closed when a counter cannot be read.
  const value = Number((await kv.get(key)) ?? "0");
  if (!Number.isFinite(value)) {
    throw new Error("damaged counter");
  }
  return value;
}

async function bump(kv, key, ttlSeconds) {
  try {
    const next = (await count(kv, key)) + 1;
    await kv.put(key, String(next), { expirationTtl: ttlSeconds });
  } catch {
    // A KV write error must not break a send that already happened.
  }
}

export default {
  async fetch(request, env) {
    if (request.method !== "POST") {
      return new Response("Method not allowed", { status: 405 });
    }

    let body;
    try {
      const raw = await request.text();
      if (raw.length > MAX_BODY) {
        return new Response("Too large", { status: 413 });
      }
      body = JSON.parse(raw);
    } catch {
      return new Response("Bad JSON", { status: 400 });
    }

    // Only a JSON object is a request: null or a plain value would throw at body.website below.
    if (!body || typeof body !== "object" || Array.isArray(body)) {
      return new Response("Bad JSON", { status: 400 });
    }

    // Honeypot: the real app never fills this field.
    if (body.website) {
      return new Response("OK", { status: 200 });
    }

    const message = String(body.message ?? "").trim();
    if (!message || message.length > MAX_MESSAGE) {
      return new Response("Bad message", { status: 400 });
    }

    const log = typeof body.log === "string" ? body.log.slice(0, MAX_LOG) : "";
    const version = String(body.version ?? "unknown").slice(0, 32);
    const windows = String(body.windows ?? "unknown").slice(0, 64);
    const contact = String(body.contact ?? "").slice(0, 128);

    const kv = env.RATE_LIMIT;
    const now = new Date();
    const day = now.toISOString().slice(0, 10);
    const hour = now.toISOString().slice(0, 13);
    const ip = request.headers.get("CF-Connecting-IP") ?? "unknown";
    const ipHourKey = `fb:ip:${ip}:${hour}`;
    const ipDayKey = `fb:ip:${ip}:${day}`;
    const totalKey = `fb:total:${day}`;

    if (kv) {
      let ipHour, ipDay, total;
      try {
        [ipHour, ipDay, total] = await Promise.all([
          count(kv, ipHourKey),
          count(kv, ipDayKey),
          count(kv, totalKey),
        ]);
      } catch {
        // Fail closed: when the counters cannot be read, nothing is sent.
        return new Response("Limits unavailable", { status: 503 });
      }
      if (ipHour >= PER_IP_HOUR || ipDay >= PER_IP_DAY || total >= TOTAL_DAY) {
        return new Response("Too many", { status: 429 });
      }
    } else {
      // Without the binding no limits apply. Each request logs that, so a deploy without it shows up.
      console.warn("feedback: RATE_LIMIT is not bound, so no send limits apply");
    }

    const text = [
      message,
      "",
      "---",
      `Machitan ${version}`,
      `${windows}`,
      contact ? `Contact: ${contact}` : "Contact: (none given)",
      log ? `\nDiagnostics log attached by user:\n${log}` : "",
    ].join("\n");

    const res = await fetch("https://api.resend.com/emails", {
      method: "POST",
      headers: {
        Authorization: `Bearer ${env.RESEND_API_KEY}`,
        "Content-Type": "application/json",
      },
      body: JSON.stringify({
        from: env.FEEDBACK_FROM,
        to: [env.FEEDBACK_TO],
        subject: `Machitan feedback (${version})`,
        text,
        ...(contact.includes("@") ? { reply_to: contact } : {}),
      }),
    });

    if (!res.ok) {
      return new Response("Mail failed", { status: 502 });
    }

    if (kv) {
      await Promise.all([
        bump(kv, ipHourKey, 3600),
        bump(kv, ipDayKey, 90000),
        bump(kv, totalKey, 90000),
      ]);
    }
    return new Response("OK", { status: 200 });
  },
};
