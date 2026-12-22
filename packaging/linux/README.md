# TSDM Linux AppImage

The x86-64 AppImage includes the .NET 10 runtime and app-local ICU. It uses the
host's glibc, graphics and desktop libraries, fonts, OpenSSL, and session
services. TSDM uses X11 on Linux and XWayland on Wayland desktops by default.

## Build and launch

With the .NET 10 SDK and the executable x86-64 AppImage of [appimagetool 1.9.1],
run this command from the repository root:

```sh
packaging/linux/build-appimage.sh /path/to/appimagetool ./TSDM-x86_64.AppImage
./TSDM-x86_64.AppImage
```

The packaging tool downloads the AppImage runtime. On a machine without FUSE,
run `./TSDM-x86_64.AppImage --appimage-extract-and-run`. Linux CI builds and
smoke-tests a temporary bundle, then deletes it. Use the build command above
when you want to keep a copy.

The build script sets directories to `0755` and files to `0644`, except
`AppRun`, `Tsdm.App` and `createdump`, which stay `0755`. Newer continuous
builds of appimagetool then show no file-mode warnings. The smoke test reads
the modes from the bundle's squashfs metadata and fails if any of them differ.

## Version

The TSDM version comes from the nearest `vX.Y.Z` git tag, through MinVer (see
`Directory.Build.props`). Nothing has to be edited by hand. To build a release,
tag the commit, then build from a clone that has its tags. The same applies to
the Windows zip's `dotnet publish`:

```sh
git tag v1.2.3
packaging/linux/build-appimage.sh /path/to/appimagetool ./TSDM-1.2.3-x86_64.AppImage
```

A build from a later commit reports `1.2.4-dev.0.N`, where N counts the commits
since the tag. A build without git metadata, such as a source archive or the
Linux CI container, reports `0.0.0-dev.0`. A shallow clone without the tag
reports the same. Help ▸ About TSDM... shows this version and strips the commit
hash after `+`.

## Update check

Builds made with `-p:TsdmAppImage=true` (as `build-appimage.sh` does) check GitHub Releases
for a newer stable TSDM release about 5 seconds after startup, but only while they run from
an AppImage (`APPIMAGE` points to it). The Windows portable zip does the same when built with
[`packaging/windows/build-portable.sh`](../windows/README.md) (which passes
`-p:TsdmWindowsPortable=true`). Other builds, such as `dotnet run` and
distribution packages, never make the request. Packages that report the fallback version
`0.0.0-dev.0` (with or without a commit count) also skip the request. Users can turn the
check off in Tools ▸ Options ▸ Environment ▸ General.

## Desktop integration

The AppImage includes the desktop entry, icon, MIME package and AppStream metainfo under
`usr/share/` (`org.tsdm.TSDM.desktop`, `org.tsdm.TSDM.svg`, `org.tsdm.TSDM.xml`,
`org.tsdm.TSDM.appdata.xml`). An AppImage integrator can register them from there.
When `appstreamcli` is installed, appimagetool validates the metainfo and stops the build
on errors. Run `appstreamcli validate --no-net packaging/linux/org.tsdm.TSDM.appdata.xml`
after editing it. The Linux CI image also installs `gpg`, so the packaging check prints no
appimagetool warnings and fails if one appears. To register TSDM yourself as a handler for
`.sql` (`application/sql`) and `.sqlplan` (`application/x-sqlplan`) files and add it
to the application menu, run this from a repository checkout:

```sh
packaging/linux/install-desktop-integration.sh ./TSDM-x86_64.AppImage
packaging/linux/install-desktop-integration.sh --uninstall
```

The script writes to `$XDG_DATA_HOME` (default `~/.local/share`) and refreshes
the MIME and desktop databases. Choose TSDM as the default application in the
file manager's Open With dialog.

`org.tsdm.TSDM.svg` is the source of every TSDM icon. After changing it, run
`packaging/generate-app-icons.sh` (needs `rsvg-convert` and `python3`) to regenerate the
window and title-bar PNGs and `tsdm.ico`, the Windows executable icon, in
`src/Tsdm.App/Assets/AppIcon/`.

[appimagetool 1.9.1]: https://github.com/AppImage/appimagetool/releases/tag/1.9.1

## Verification

The automated smoke test uses Xvfb, xdotool, xclip, a D-Bus session, and Python 3
with PyGObject and AT-SPI introspection bindings:

```sh
xvfb-run -a -s '-screen 0 3200x2200x24' dbus-run-session -- \
  packaging/linux/smoke-appimage.sh ./TSDM-x86_64.AppImage
```

The smoke test checks the loaded .NET and ICU libraries, the window width at
100%, 150% and 200% Avalonia scaling, the AT-SPI frame and New Query toolbar
button, and Unicode clipboard transfer in both directions between xclip and a new text
file editor (File > New > File, Text File). It also validates the bundled desktop
entry, installs the desktop integration into a temporary profile, checks the
`.sql`/`.sqlplan` registration, and opens `plan, v2.sqlplan` through the installed entry.

For desktop verification:

1. Launch the AppImage as a regular user on X11 or XWayland. Set display scaling
   to 100%, 150% and 200% in the desktop settings and relaunch at each scale.
   Check that labels are readable, controls respond at the visible pointer
   location, and menus and the Connect dialog fit on the display.
2. Open a text file with Ctrl+Alt+N and choose Text File. Paste
   `SELECT N'Olá 日本語';` from a separate text editor, select and copy it in TSDM, then paste back into the external editor.
   Compare the full text. Results-grid TSV and header copying are tracked in R-06.
3. Start Orca on that desktop and enable speech. Launch the AppImage. Focus the
   New Query toolbar button with Tab and listen for its name and button role.
   Press Enter and listen for the Connect dialog title, then Tab through the
   fields and listen for their names. Use Escape to return to the shell and verify focus returns.
   Record the desktop, display backend, Orca version and any missing announcement.
