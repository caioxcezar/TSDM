# TSDM Windows Portable ZIP

The Windows x64 portable archive (`TSDM-<version>-win-x64.zip`) contains a single
self-contained executable (`TSDM\TSDM.exe`) with the .NET 10 runtime and native
libraries bundled inside, plus the `TSDM\Themes\` palette files beside it. No
installer or separate .NET runtime is required.

## Build from a tagged checkout

Both scripts require the .NET 10 SDK and `git`, and require `HEAD` to be on a
single `vX.Y.Z` (or `vX.Y.Z-<prerelease>`) release tag so MinVer embeds the
exact tagged version across all TSDM assemblies.

On Linux, macOS, or Git Bash (also requires `python3`):

```sh
git checkout v1.4.0
packaging/windows/build-portable.sh
# Or choose an explicit output path:
packaging/windows/build-portable.sh ./TSDM-1.4.0-win-x64.zip
```

On Windows PowerShell:

```powershell
git checkout v1.4.0
.\packaging\windows\build-portable.ps1
# Or choose an explicit output path:
.\packaging\windows\build-portable.ps1 .\TSDM-1.4.0-win-x64.zip
```

Each script:

1. Checks that `HEAD` points to a single `vX.Y.Z` release tag.
2. Publishes `src/Tsdm.App/Tsdm.App.csproj` for `win-x64` (`-c Release`,
   `--self-contained true`, `-p:TsdmWindowsPortable=true`,
   `-p:PublishReadyToRun=true`, `-p:PublishSingleFile=true`,
   `-p:IncludeNativeLibrariesForSelfExtract=true`,
   `-p:EnableCompressionInSingleFile=true`, `-p:DebugType=none`,
   `-p:DebugSymbols=false`, `-warnaserror`).
3. Stages `TSDM/TSDM.exe` (renamed from `Tsdm.App.exe`) and `TSDM/Themes/`,
   excluding native `.pdb` files and failing on unexpected publish output.
4. Packs the `TSDM/` tree into a reproducible zip with sorted entries and the
   tagged commit's UTC timestamp.
5. Verifies the zip before moving it to the final output path.

## Verify an existing archive

To verify any Windows portable zip against its expected release version:

```sh
dotnet run packaging/windows/verify-portable.cs -- ./TSDM-1.4.0-win-x64.zip 1.4.0
```

The verifier checks:

- The archive contains `TSDM/TSDM.exe`, `TSDM/Themes/Palettes/*.json`, and
  `TSDM/Themes/EditorPalettes/*.json`, and no `.pdb` or unexpected files.
- `TSDM/TSDM.exe` is a Windows PE executable with a valid .NET single-file
  bundle containing `Tsdm.App.dll`, `Tsdm.Core.dll`, `Tsdm.Data.dll`, and
  `Tsdm.Scripting.dll`.
- Every TSDM assembly carries the expected tagged `AssemblyInformationalVersion`
  (before `+`) and `AssemblyVersion` (`X.Y.Z.0`).
- `Tsdm.App.dll` carries `AssemblyMetadata("TsdmPackage", "WindowsPortable")`.

## Update check

Passing `-p:TsdmWindowsPortable=true` embeds `TsdmPackage=WindowsPortable` in
`Tsdm.App.dll`. On Windows, `TsdmPackage.Detect` recognizes this marker, exposes
**Tools ▸ Options ▸ Environment ▸ General ▸ Check for updates on startup**, and
checks GitHub Releases for a newer stable release about 5 seconds after launch.
Other builds (`dotnet run` or publishes without `-p:TsdmWindowsPortable=true`)
hide the setting and never make the request.

## Windows smoke test

Run these checks on a Windows x64 host after extracting the zip:

1. Extract `TSDM-<version>-win-x64.zip` to a clean folder and launch
   `TSDM\TSDM.exe` (keeping the `Themes` folder next to it).
2. Open **Help ▸ About TSDM...** and confirm the TSDM row shows `<version>`
   (matching the git tag, without `+...`).
3. Open **Tools ▸ Options ▸ Environment ▸ General** and confirm **Check for
   updates on startup** is visible and enabled by default.
4. Verify the packaged build performs the startup update check:
   - **Positive check** (using a build tagged older than the latest stable
     GitHub release, e.g. `v0.9.0`): launch `TSDM\TSDM.exe` with network access
     and wait about 5 seconds. Confirm the update notice bar appears above the
     status bar (`TSDM <latest> is available.`) with **View release**, **Skip
     this version**, and **Dismiss**.
   - **Activity-log / failure check**: launch
     `TSDM\TSDM.exe -log %TEMP%\tsdm-update.log` while offline or with an
     unreachable `https_proxy`. After about 5 seconds, confirm no error dialog
     or notice appears and `%TEMP%\tsdm-update.log` records the failed check.
   - **Opt-out check**: uncheck **Check for updates on startup** in Options,
     relaunch with `-log`, wait about 5 seconds, and confirm no update-check
     entry is written to the log.
