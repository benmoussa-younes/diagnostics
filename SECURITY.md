# Security policy

- No version is supported: the software is provided as is, with no warranty, service level or promised response time.
- A private report is read on a best-effort basis; a fix, if any, lands on `main` and may be released when the owner decides.

## Report a vulnerability privately

- Do not open a public issue, pull request or discussion for a vulnerability.
- Send a private report to <younes.benmoussa@bit-crafts.com> with the version, Debian release, smallest reproduction, observed impact, suspected impact and any fix you would accept.
- There is no guaranteed acknowledgement, timeline or fix. If a fix is made it lands on `main` and a release follows only when the owner orders it.

## Scope

- In scope: the application, its probes and adapters, the diagnostic engine, the report and history stores, the export masking, the diagnostics command and the Debian packaging.
- Out of scope: NetworkManager, GNOME, Avalonia, Core and the network services contacted by a configured target; they have their own security policies.

## Security model

- The application runs as the operator, is read-only for network configuration and never invokes `sudo`, `pkexec`, polkit or a root daemon; there is no telemetry.
- It does not modify NetworkManager, routes, resolver configuration or VPN profiles.
- External commands use fixed trusted executables with an argument vector, no shell, no `PATH` lookup, a timeout and bounded output.
- Interface names are validated before optional commands; configured DNS and HTTPS targets are validated before use.
- HTTPS uses default TLS validation, does not follow redirects and reads at most 16,384 body bytes.
- Reports, history and exports are written atomically with owner-only permissions; run identifiers and paths are validated; existing index entries are deleted only after the replacement index commits.
- SSID, MAC addresses, public IP addresses and selected DNS servers are tagged sensitive; the export view omits them by default.
- Report history is bounded (50 runs / 30 days) and can be cleared explicitly.
- The default target names are known public endpoints and are editable; integration tests use only local controlled targets.
- Native AOT and trimming remain enabled, with source-generated JSON and no reflection or dynamic code.
