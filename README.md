# Diagnostics

[![Diagnostics icon](packaging/icons/hicolor/128x128/apps/diagnostics.png)](packaging/icons/diagnostics.svg)

Diagnostics is a modular, read-only desktop application for Debian GNOME that measures system health through independent modules, explains what it finds and keeps a local record without changing the system.

![Diagnostics module catalog](assets/screenshots/module-catalog.png)

![Diagnostics masked report](assets/screenshots/masked-report.png)

## Why

- Modular: a validated registry of read-only modules and probes; each declares its permissions, sensitive data, dependencies and timeout.
- Read-only by design: observation only; never mutates system configuration; no root daemon, polkit action or telemetry.
- Explanatory: five statuses (`Success`, `Failure`, `Warning`, `Indeterminate`, `Not tested`) with evidence, interpretation, limits and explicit timeouts.
- Private: local versioned JSON reports, bounded history (50 runs / 30 days) and masked export that omits the sensitive data declared by probes.
- Native desktop: Avalonia Passive View MVP on the default Core UI theme, a collapsible module catalog, probe details and a headless CLI.
- Debian-ready: Native AOT .NET 10 application, Debian package, manual page, desktop entry and icons; runs as the operator.

## Get started

- Prerequisites: Debian 13 or later amd64 with GNOME, .NET SDK matching `global.json`, Native AOT toolchain (`clang`, `zlib1g-dev`), `git` and the Scripts interpreter (`scripts`).
- Core is consumed as source from the gitignored `build-dependencies/core` at the pinned tag and commit; `tools/scripts/binaries/core-dependency.scs` clones and verifies it.

```sh
scripts run tools/scripts/binaries/core-dependency.scs
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
scripts run tools/scripts/binaries/gate.scs all
./packaging/build-deb.scs
sudo apt-get install ./artifacts/diagnostics_*.deb
```

- First check: `diagnostics --self-test`.
- Run the GUI: `diagnostics`.
- Headless diagnostics: `diagnostics --help` and `diagnostics --diagnose`.
- The package installs `/usr/lib/diagnostics/diagnostics` with its native companions, `/usr/bin/diagnostics`, the desktop entry, icons and manual page; see `packaging/INSTALL.md`.
- Build prerequisites include `dpkg-deb`, `clang`, `zlib1g-dev` and `lintian` for the package checks.

## Help

- Security: [SECURITY.md](SECURITY.md)
- Changes: [CHANGELOG.md](CHANGELOG.md)
- Licence: [LICENSE](LICENSE)

## Contributing

- Fork-only: external contributions are not accepted; forks are welcome under the licence terms.
- Issues: no public support queue; report only security problems privately.
- Workflow and build rules: [CONTRIBUTING.md](CONTRIBUTING.md).
- Security reports: [SECURITY.md](SECURITY.md), never a public issue.

## Maintainers

- Younes BENMOUSSA; maintained as is, without a support contract, service level or warranty beyond the licence.
