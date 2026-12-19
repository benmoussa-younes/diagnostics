# Install on a test host

The package is built on a build host and installed on a separate Debian test
host. Nothing is installed on the build host.

## Build and copy

```sh
scripts run tools/scripts/binaries/core-dependency.scs
./packaging/build-deb.scs
sha256sum artifacts/diagnostics_0.1.0-1_amd64.deb
scp artifacts/diagnostics_0.1.0-1_amd64.deb <user>@<test-host>:
```

## Install

On the test host:

```sh
sudo apt-get install ./diagnostics_0.1.0-1_amd64.deb
diagnostics --version
diagnostics --self-test
diagnostics
```

The package installs the native binary and its two native Skia/HarfBuzz
companions under `/usr/lib/diagnostics`, the `/usr/bin/diagnostics` link, the
desktop entry, the icons, the manual page and the licences. It installs no
service, daemon or polkit action and runs no maintainer script.

## Prove it

1. `diagnostics --self-test` prints `SELF-TEST PASS` and exits 0.
2. The application starts from the desktop entry, runs the default network
   check and shows the link, DNS and HTTPS probes.
3. The local report is written under
   `~/.local/state/benmoussa/diagnostics/reports/`; `Export masked report`
   writes a masked copy without SSID, MAC addresses, public IP addresses or
   selected DNS servers.
4. `diagnostics --diagnose --json` exits 0 and prints a JSON report with
   schema version `0.1.0`.
5. A second launch surfaces the running window and the new process exits.
6. `dpkg -L diagnostics` lists only the expected files; no service or polkit
   file is installed.

## Uninstall and rollback

```sh
sudo apt-get remove diagnostics
```

The `0.1.0` initial release has no earlier version to roll back to. After a
future upgrade, install the previous `.deb` with `sudo apt-get install
--reinstall ./diagnostics_<previous-version>-1_amd64.deb`. User configuration
and reports under `~/.config/benmoussa/diagnostics` and
`~/.local/state/benmoussa/diagnostics` are intentionally left untouched by
remove and upgrade.
