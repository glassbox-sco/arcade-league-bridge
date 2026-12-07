# Arcade League Bridge Preview 13 — Windows installer

This installer kit packages the Preview 13 source as a per-user Windows x64 setup executable.

## What the installer does

- Installs to `%LOCALAPPDATA%\Programs\Arcade League Bridge`; administrator rights are not required.
- Includes the .NET runtime using a self-contained `win-x64` publish, so the target PC does not need the .NET runtime installed separately.
- Adds a Start Menu shortcut and optionally a desktop shortcut.
- Offers an optional Windows sign-in startup task.
- Starts in the system tray by default; the installer lets the user turn that off if they want the setup dashboard shown on launch.
- Preserves existing per-user settings and paired-device details during upgrades.
- Keeps local screenshot copies in the player's Pictures folder (`Pictures\Arcade League Bridge\Screenshots`), with a LocalAppData fallback.

## Build requirements

Build on Windows 10/11 x64 with:

1. .NET 10 SDK.
2. Inno Setup 6.3 or later, or Inno Setup 7 (the compiler executable is `ISCC.exe`).

Official downloads:

- .NET 10 SDK: https://dotnet.microsoft.com/download/dotnet/10.0
- Inno Setup: https://jrsoftware.org/isinfo.php

## Build

From this folder, double-click `BuildInstaller.cmd`, or run:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\BuildInstaller.ps1
```

Before restoring .NET packages, the script compiles a tiny temporary Inno Setup probe containing the same `x64compatible` directives as the real installer. This confirms compiler capability directly instead of relying only on Windows executable version metadata (which can report `0.0.0.0` for Inno Setup 7). The probe folder is removed automatically.

The script then makes a clean temporary copy of the source in a path without percent (`%`) characters, restores and publishes from that copy, pins `BaseIntermediateOutputPath` and `MSBuildProjectExtensionsPath` to the same temporary `obj` folder, and verifies that `project.assets.json` exists before publishing. The temporary build copy is retained if any build step fails. A freshly extracted source ZIP can be built without manually running `dotnet restore`.

The resulting file is:

```text
..\artifacts\installer\ArcadeLeagueBridge-0.6.0-preview13-win-x64-setup.exe
```

The publish output is retained in `..\artifacts\publish\win-x64` for inspection.

## Notes

- This is an x64 Windows installer, not a Windows 7 build.
- The installer is not code-signed. Windows may show an Internet-download/unknown-publisher warning until the installer and application are signed with a trusted code-signing certificate.
- The installer does not deploy, migrate, or alter Arcade League production services or data.
- The final Setup.exe must be generated on Windows with the required SDK and Inno Setup compiler.
