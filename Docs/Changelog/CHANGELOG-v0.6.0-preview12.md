# Arcade League Bridge v0.6.0 — Avalonia Preview 12

## Popup chrome and close-key hint
- Removed the custom popup title strip, its “ARCADE LEAGUE BRIDGE” label, and its X close button.
- Added a compact native UI hint showing the currently assigned cabinet Back key.
- The hint updates from `BridgeSettings.CabinetBackKey`; it displays `ESC` by default and reflects any key assigned in the main window's Keys & Controls page.
- Pressing the configured Back key while the Challenge dropdown is closed closes the submission popup and returns focus to the game. If the dropdown is open, the first press closes the dropdown as before.
- Renamed the Back mapping caption to “CLOSE POPUP · RETURN TO GAME” so its behaviour is clear when assigning the key.

## Preserved
- The global submission shortcut (F10 by default) and the tray-resident Bridge process remain active after the popup closes.
- Submission, screenshot capture, challenge selection, validation, retry and upload code are otherwise unchanged.
- No production API calls, deployments, migrations, or production data changes were made.

## Validation
- AXAML XML parsing, code-behind event references, configured-key binding references and ZIP integrity checked.
- .NET compilation was not run in this environment; compile verification remains with the Windows test machine.
