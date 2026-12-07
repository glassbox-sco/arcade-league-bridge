# Installer build kit fix 3 — 2026-11-30

## Fix: build from a clean path that cannot contain `%`

The latest Windows log still showed NETSDK1004. The PowerShell traceback displayed `%20` in the extracted build-kit path. Microsoft's NETSDK1004 documentation lists a project path containing a percent character as a cause of the missing `obj/project.assets.json` error.

The build script now copies the source into a fresh temporary directory whose path is checked to contain no percent characters. It excludes stale `bin`, `obj`, and `artifacts` folders from the copy. NuGet restore and publish use the same explicit `BaseIntermediateOutputPath` and `MSBuildProjectExtensionsPath`, and the script verifies that the expected `obj/project.assets.json` exists before publish starts. If restore reports success but the file is absent, the script reports any assets file found elsewhere and retains the temporary build copy for diagnosis.

After a successful publish, Inno Setup compiles from the temporary clean tree. The resulting Setup.exe is copied back to the original source tree's `artifacts/installer` folder. Application source, Preview 12 UI, tray startup, hotkeys, settings, pairing, and submission code are unchanged.
