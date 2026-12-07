# Installer build fix — Inno Setup 7 detection

## Problem

Some Inno Setup 7 installations expose `0.0.0.0` through the Windows executable `ProductVersion` metadata. The previous prerequisite check treated that placeholder as the actual compiler version and stopped before compilation.

## Fix

- The installer script now ignores zero/placeholder executable version metadata.
- It uses the installation folder name as an informational fallback for Inno Setup 7.
- Most importantly, it performs a temporary compile probe using both `ArchitecturesAllowed=x64compatible` and `ArchitecturesInstallIn64BitMode=x64compatible`, the exact directives used by the real installer.
- A compiler is accepted when that feature probe succeeds. Older compilers receive a clear compatibility error including the compiler output.
- The temporary probe folder is removed whether the probe succeeds or fails.

## Scope and safety

Only the installer build prerequisite check and its documentation changed. No application source, screenshot behaviour, personal-best lookup, installer configuration, live website, Supabase project, or production data was changed.

## Validation

The PowerShell source was inspected and static checks confirmed the false `0.0.0.0` rejection is removed, both architecture directives are probed, the compiler exit code is checked, and cleanup is in a `finally` block. A Windows build could not be executed in this environment; run `Installer\BuildInstaller.cmd` on the Windows PC to validate the actual local toolchain.
