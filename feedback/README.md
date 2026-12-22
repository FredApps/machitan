# Machitan feedback backend

Suggestions land in Sam's email. Users never open a mail client.

## Setup (once, ~15 minutes)

1. Resend (resend.com): free tier 3,000 emails/month. Verify a sending
   domain, or use their onboarding sender for testing. Create an API key.
2. Cloudflare Workers: create a Worker, paste `worker.js`, deploy.
3. Worker secrets (Settings > Variables):
   - `RESEND_API_KEY` = the Resend key
   - `FEEDBACK_TO` = Sam's email
   - `FEEDBACK_FROM` = e.g. `Machitan Feedback <feedback@yourdomain>`
4. Optional: KV namespace bound as `RATE_LIMIT` for 5/hour per IP.
5. Put the Worker URL into `FeedbackDialog.Endpoint`, drop
   `FeedbackDialog.cs` into `Shell/`, call
   `FeedbackDialog.ShowAsync(root, version)` from Settings > About.
6. Strings: the dialog text above is hardcoded English placeholders;
   move to Strings.resx / Strings.id.resx before shipping.

## Notes

- The exe only knows a public URL; the Resend key stays in the Worker.
- Honeypot field + size caps + optional rate limit keep spam down.
- Diagnostics log attaches only when the user ticks the box (default off).
- Contact email becomes Reply-To, so Sam can answer directly.
