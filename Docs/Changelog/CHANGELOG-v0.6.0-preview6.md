# Arcade League Bridge v0.6.0 — Avalonia Preview 6

## Submission popup redesign

- Replaced the two-stage launcher/form flow with one direct submission popup matching the supplied score-popup reference.
- Rebuilt the popup presentation with native Avalonia controls: live connection/player status, screenshot preview, live Challenge selector, result field, status/rules text, large Submit Score button, Settings and Controls shortcuts, and close action.
- Added a purpose-made ambient neon arcade-room background image only. It contains no text, buttons, status labels, forms, or UI controls; those remain live Avalonia elements.
- Kept the main application launch window as the setup dashboard for pairing, connection checks, settings, and cabinet controls.

## Global shortcut fix

- Fixed Windows error 1408 by registering the hotkey on the same native listener thread that creates its target window.
- Kept the shortcut listener independent of the popup lifetime so closing a popup does not unregister F10.
- Closing the popup clears the window reference; the next F10 press creates a fresh popup and screenshot.

## Preserved behaviour

- Existing challenge retrieval, screenshot evidence upload, result validation, idempotency/retry handling, and score submission path are retained.
- No production data, live deployment, or Supabase migrations performed.

## Verification

- Source-level XML parsing and event/control-name checks performed.
- .NET compilation cannot be run in this environment; a Windows `dotnet build -c Release` is still required.
