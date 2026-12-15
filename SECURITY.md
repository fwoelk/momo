# Security policy

XR Claw is a research prototype. Its agent runs tools in a sandbox on the OpenClaw Server, so security reports matter.

## Reporting a vulnerability

Do not open a public issue. Report it privately through GitHub: **Security** tab → **Report a vulnerability**. Please include the affected version or commit, the steps to reproduce, and the impact.

You will get an answer within two weeks. Fixes go into the next release; see [CHANGELOG.md](CHANGELOG.md).

## Supported versions

Only the latest release and `main` get fixes.

## Scope

- The Unity client, the `xrclaw` OpenClaw plugin, the OpenClaw Server package (`openclaw-server-package/`) and the XR Claw Server in `tools/`.
- OpenClaw itself: report to the [OpenClaw project](https://github.com/openclaw/openclaw).
