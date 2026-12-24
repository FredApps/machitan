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
4. Required: KV namespace bound as `RATE_LIMIT`. It holds the send limits: 5 per IP per hour, 10 per IP per day, and 80 in total per day. Without it, the Worker sends with no limits and logs a warning on each request.
5. Put the Worker URL into `FeedbackDialog.Endpoint`, drop
   `FeedbackDialog.cs` into `Shell/`, call
   `FeedbackDialog.ShowAsync(root, theme)` from Settings > About, as the Settings page calls it:
   `FeedbackDialog.ShowAsync(Sections.XamlRoot, Sections.ActualTheme)`.
6. Strings: the dialog's text is already in `Translations/Strings.resx` and
   `Strings.id.resx` (the `Fb*` and `SetFeedback*` keys). Change it there, not in the dialog.

## Notes

- The exe only knows a public URL; the Resend key stays in the Worker.
- Honeypot field + size caps + the rate limit keep spam down.
- Diagnostics log attaches only when the user ticks the box (default off).
- Contact email becomes Reply-To, so Sam can answer directly.
- The rate limit keeps the sender's IP address in KV, under `fb:ip:<ip>:<hour>` (kept for an hour) and `fb:ip:<ip>:<day>` (kept for 25 hours).
