# Arcade League Bridge v0.6.0 – Avalonia Preview 2

## Fixes
- Fixed the malformed conditional expression in the cabinet-confirm status message in `SubmissionWindow.axaml.cs`.
- The selected challenge result type is now resolved to a local label before interpolation, avoiding the colon parsing error reported by the C# compiler.

## Scope
- No API, database, pairing, screenshot, or submission behaviour changed.
- This is a compile correction to Preview 1.

## Verification
- Source-level check: the reported malformed interpolation is corrected.
- A Windows/.NET build has not been run in this environment; run `dotnet clean` and `dotnet build -c Release` locally.
