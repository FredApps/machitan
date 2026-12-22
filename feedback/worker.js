// Machitan feedback endpoint. Receives JSON from the app, emails it to Sam.
// Deploy: Cloudflare Workers. Secrets: RESEND_API_KEY, FEEDBACK_TO, FEEDBACK_FROM.
// Optional KV binding RATE_LIMIT for per-IP throttling.

const MAX_MESSAGE = 10000;
const MAX_LOG = 200000;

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

    if (env.RATE_LIMIT) {
      const ip = request.headers.get("CF-Connecting-IP") ?? "unknown";
      const key = `fb:${ip}`;
      const count = Number((await env.RATE_LIMIT.get(key)) ?? "0");
      if (count >= 5) {
        return new Response("Too many", { status: 429 });
      }
      await env.RATE_LIMIT.put(key, String(count + 1), { expirationTtl: 3600 });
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
    return new Response("OK", { status: 200 });
  },
};
