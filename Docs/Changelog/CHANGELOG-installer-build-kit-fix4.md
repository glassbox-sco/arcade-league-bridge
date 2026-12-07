# Installer build kit fix 4 — 2026-11-30

## Fix: remove deprecated Inno Setup architecture identifier warning

Updated the Inno Setup `[Setup]` directives from `x64` to `x64compatible` for both `ArchitecturesAllowed` and `ArchitecturesInstallIn64BitMode`. This is the recommended identifier for an x64 application and also allows installation on Windows 11 Arm64 systems that can run x64 applications under emulation.

The installer now requires Inno Setup 6.3 or later (or Inno Setup 7), because `x64compatible` was introduced in Inno Setup 6.3. The build script checks the compiler version and reports a clear prerequisite error before compilation if an older compiler is selected.

No application source, runtime identifier, install location, startup tasks, or Preview 12 behaviour was changed.
