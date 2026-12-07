# Installer build kit fix 2 — 2026-11-30

## Fix: restore and publish in one MSBuild invocation

The previous fix ran `dotnet restore` and then `dotnet publish --no-restore`. The user's Windows output showed that restore reported success, but the subsequent publish still could not find `obj\project.assets.json` (NETSDK1004).

The build script now invokes `dotnet publish` **without** `--no-restore`, so the publish operation performs NuGet restore itself with the exact same project path, `win-x64` runtime identifier, self-contained setting, and build properties. `RestoreForce=true` also requests a fresh dependency resolution. This removes the fragile hand-off between two independent commands.

The output folder is still cleaned before publishing, and Inno Setup is still invoked only after `ArcadeLeagueBridge.exe` is verified in the publish folder. Application source, installer identity, startup options, and install/uninstall behaviour are unchanged.
