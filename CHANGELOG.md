# Changelog

All notable changes to this project are documented in this file.

- Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).
- Versioning: [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.1.0] - 2026-12-19

### Added

- Modular Diagnostics desktop application for Debian and GNOME on .NET 10 with Native AOT.
- Passive View MVP screens: collapsible module catalog, network summary, probe details, masked report preview and run history, using Core 0.5.0 default Verdant Signal theme only.
- Module catalog with framed probe rows, explicit `Timeout:` chips, dependency and essential labels, persisted expansion state and a scrollable list for many modules.
- Common diagnostic engine with five statuses, probe dependencies, per-probe timeout, cancellation, progress reporting and summary aggregation.
- `network` module first slice with link (NetworkManager), DNS (system resolver) and HTTPS (bounded GET) probes.
- Configurable DNS and HTTPS targets, defaulting to `debian.org` and `https://www.debian.org/`, persisted in XDG config under the `benmoussa` vendor namespace.
- Versioned local JSON report schema `0.1.0` with `runId`, probe measurements, evidence, interpretations and limits.
- Bounded per-run local history under XDG state, grouped by day, with read-only past-run mode and clear action.
- Masked export view that removes SSID, MAC addresses, public IP addresses and selected DNS servers by default.
- Headless `--diagnose`, `--self-test`, `--export` and pure-JSON `--json` commands.
- Unit, integration, headless view, theming, fake/fixture/mock and extensibility tests, plus a controlled local TLS target.
- Debian `.deb` package with desktop entry, scalable and hicolor icons, manual page, dependency SBOM and full third-party licence texts, built by `packaging/build-deb.scs`.
- Scripts gate, CI, GUI smoke, signed-tag release workflows with attestations, and Dependabot configuration.

### Security

- Read-only operation with no root daemon, polkit action or telemetry.
- Argument-vector process execution with trusted executables, timeouts and bounded output.
- Atomic owner-only report, history and export files with validated identifiers and bounded retention.
- HTTPS default TLS validation, no redirects, bounded 16,384-byte body read and no credential-bearing URLs.
- Report history bounded to 50 runs / 30 days; new runs clear the previous report to avoid stale status.
- Masked export also redacts MAC-derived predictable interface names (`wlx<mac>`, `enx<mac>`) in every report field.
