// Machitan feedback endpoint. Receives JSON from the app, emails it to Sam.
// Deploy: Cloudflare Workers. Secrets: RESEND_API_KEY, FEEDBACK_TO, FEEDBACK_FROM.
// KV binding RATE_LIMIT for throttling (without it, no limits apply).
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
const PER_IP_HOUR = 5;
const PER_IP_DAY = 10;
const TOTAL_DAY = 80;

async function count(kv, key) {
  try {
    return Number((await kv.get(key)) ?? "0");
  } catch {
    return 0;
  }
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
      body = await request.json();
    } catch {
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
      const [ipHour, ipDay, total] = await Promise.all([
        count(kv, ipHourKey),
        count(kv, ipDayKey),
        count(kv, totalKey),
      ]);
      if (ipHour >= PER_IP_HOUR || ipDay >= PER_IP_DAY || total >= TOTAL_DAY) {
        return new Response("Too many", { status: 429 });
      }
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
