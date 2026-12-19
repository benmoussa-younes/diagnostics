# Packaging

`build-deb.scs` builds the Debian binary package from the working copy with
`dpkg-deb`; it does not need debhelper. It publishes the Native AOT binary,
stages the desktop entry, the icons, the manual page and the legal notices,
then writes `artifacts/diagnostics_<version>-1_amd64.deb`.

The `debian/` directory carries the control, changelog, copyright, manual page,
install-list and lintian metadata for the package; there is no `rules` file
because this source package is not built by debhelper. It is not a buildable
source package today: the projects consume Core from the pinned
`build-dependencies/core` clone, and a Debian source package must ship its
build inputs; the binary package built by this script is the shipping artifact
and the source archive from the release includes this repository only.

Prerequisites: the .NET SDK pinned by `global.json`, a clang toolchain for
Native AOT, `dpkg-deb`, and Core present at the `CORE_VERSION`/`CORE_COMMIT`
pin in `build-dependencies/core`.

The package installs `/usr/lib/diagnostics/diagnostics` with its
`libSkiaSharp.so` and `libHarfBuzzSharp.so` companions and the
`/usr/bin/diagnostics` link. Notices, copyright and the full licence texts
referenced by `THIRD-PARTY` are installed under
`/usr/share/doc/diagnostics/LICENSES/`. It needs no daemon, polkit action or
maintainer script; everything runs as the operator.

`lintian` on the hand-built binary reports the three libraries embedded in
`libSkiaSharp.so` (freetype, libjpeg, libpng), the zlib embedded in the Native
AOT binary and the missing Debian bug closure. They are expected and documented
in `debian/diagnostics.lintian-overrides`: the AOT bundle embeds its runtime
and Skia's copies, and the package is not uploaded to the Debian archive.
