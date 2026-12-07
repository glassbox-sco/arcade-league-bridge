# Installer build kit fix — 2026-11-30

## Fix: restore NuGet packages before publish

The previous `BuildInstaller.ps1` invoked `dotnet publish` without an explicit restore step. On a freshly extracted source package, publish failed with `NETSDK1004` because `obj\project.assets.json` was missing.

The build script now:

1. Runs `dotnet restore` explicitly for the selected runtime identifier (`win-x64`) with `SelfContained=true`.
2. Stops with the restore exit code if NuGet restore fails.
3. Verifies that `obj\project.assets.json` exists before continuing.
4. Runs `dotnet publish` with matching runtime/self-contained settings and `--no-restore`.
5. Continues to Inno Setup only after a successful publish and executable check.

The application source, startup options, installer identity and installation behaviour are unchanged.
