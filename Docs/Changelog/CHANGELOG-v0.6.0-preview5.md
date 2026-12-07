# Arcade League Bridge v0.6.0 — Avalonia Preview 5

## Correct popup design

- Replaced the incorrect CRT-style form artwork with the exact arcade-room popup mockup supplied by the user.
- Initial F10 popup now presents the side arcade cabinets, neon arcade floor, Arcade League Bridge logo, connection/player status strip, central red Submit Score button, Connect to Arcade League, Settings, Hotkeys & Controls and About actions.
- Removed the sample machine/player strings and image-viewer Edit/Share badges from the supplied artwork; live connection status, machine name and player username are rendered over the exact design.
- The central red action advances into the existing screenshot, live Challenge selection and score/time entry stage. Existing validation, proof upload, retry/idempotency and submission logic remain in place.

## F10 / tray regression fix

- The submission popup no longer uses `ShowDialog` with the hidden main window as owner.
- The popup opens independently, modeless and topmost, so F10 can show it even after the main setup window has been hidden to the tray.
- Connect, Settings and Controls actions bring the setup dashboard back before navigating.
- Added a local keydown fallback when the main dashboard itself has focus.
- Dashboard shortcut status now reports the actual Windows registration result and is not overwritten by background connection refreshes.

## Scope

- Main launch window remains the setup dashboard for pairing, connection checks and key/control configuration.
- No API contract, authentication, screenshot evidence format, upload or score validation logic changed.
- No deployment, migration or production data modification.

## Verification

- AXAML/XML parsing and asset/archive checks performed locally.
- .NET build/runtime cannot be executed in this environment because the .NET SDK is unavailable. Run `dotnet clean`, `dotnet restore` and `dotnet build -c Release` on the Windows development machine.
