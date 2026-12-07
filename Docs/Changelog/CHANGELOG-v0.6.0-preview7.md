# Arcade League Bridge v0.6.0 — Avalonia Preview 7

## Popup polish
- Repositioned and enlarged the Retake Screenshot action so the full control sits inside the screenshot bezel and submission panel.
- Removed Settings and Controls shortcuts from the submission popup; those remain available from the main setup window and tray menu.
- Added rounded clipping for the popup surface so the background artwork does not show through square window corners.
- Moved the animated neon outline into a dedicated overlay border above the artwork and controls.
- Matched the conic-gradient first/last colours to remove the colour seam and increased the popup animation speed for visible movement.

## Tray-first startup
- The setup dashboard now starts hidden in the system tray by default, including on first launch.
- The tray menu remains the route to open the dashboard, pair the PC, or open Settings.
- A settings migration changes existing Preview 6 installs to the new tray-first default once, while preserving a deliberate startup preference saved from Preview 7 onward.
- The main window no longer creates a visible taskbar entry until the user opens it from the tray.
- Pairing status refresh starts in the background even while the setup window is hidden.

## Preserved behaviour
- The F10 listener remains active when the main window and submission popup are hidden/closed.
- Each F10 popup open captures a fresh screenshot.
- The score validation, screenshot evidence upload, idempotent submission and safe retry workflow are unchanged.
- No production data or website services were modified.

## Validation
- AXAML XML well-formedness checked.
- Removed popup button event handlers and references checked.
- Source archive integrity checked after packaging.
- .NET compilation was not run in this environment because the .NET SDK is unavailable.
