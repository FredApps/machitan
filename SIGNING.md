# Code signing (SignPath Foundation)

Machitan's installers are signed through the SignPath Foundation free
open-source program. The workflow already has the signing steps; they stay
skipped until the values below exist, and the installers are unsigned
until then.

## What only Sam can do

1. Apply at https://signpath.org/apply with the repo
   (github.com/mujairkitten/machitan, GPL-3.0, GitHub Actions builds).
   Approval is manual and takes days.
2. After approval, in the SignPath console:
   - Create a project (slug `machitan`).
   - Add GitHub Actions as a trusted build system for this repo.
   - Create an artifact configuration (slug e.g. `installers`) that signs
     the PE files inside the uploaded zip: all four `Machitan-Setup-*.exe`.
   - Create a signing policy (slug `release-signing`) bound to the
     Foundation certificate.
   - Create a CI user and an API token for it.
   - Note the organization ID.
3. In the GitHub repo, Settings > Secrets and variables > Actions:
   - Secret `SIGNPATH_API_TOKEN`: the CI user's API token.
   - Variable `SIGNPATH_ORGANIZATION_ID`: the organization ID.
   - Variable `SIGNPATH_PROJECT_SLUG`: `machitan`.
   - Variable `SIGNPATH_SIGNING_POLICY_SLUG`: `release-signing`.
   - Variable `SIGNPATH_ARTIFACT_CONFIGURATION_SLUG`: the artifact
     configuration slug from step 2.
4. Add the attribution SignPath asks of open-source projects to README.md:
   "Free code signing provided by SignPath.io, certificate by SignPath
   Foundation."

## Notes

- SignPath Foundation signs artifacts built by the trusted CI only.
  Local builds from build-installer.cmd stay unsigned; release installers
  come from GitHub Actions.
- The Foundation certificate is OV with accrued SmartScreen reputation
  across many open-source projects, so signed installers usually pass
  SmartScreen without the unknown-publisher warning.
- Signing covers the four installers. The uninstaller inside is signed by
  Inno Setup only when a sign tool is configured there; check after the
  first signed release whether it needs the same treatment.
