# v0.6.0 Preview 13

## Added: permanent local screenshot copies

- Captures are saved into the user's Pictures folder under `Arcade League Bridge\Screenshots`.
- LocalAppData and application-settings-folder fallbacks are used if the preferred Pictures folder is not writable.
- The exact lossless WebP/PNG captured before the popup appears remains the file shown in the popup and uploaded as evidence.
- Retakes create new files; previous captures are not deleted when retaking or closing the popup.
- Settings shows the effective folder and can open it in Explorer.

## Added: selected Arcade Challenge personal best

- Added `personalBest` and `personalBestAvailable` to the Bridge challenge response model.
- Popup displays the player's own best verified result for the selected standard Arcade Challenge.
- Highest score is used for High Score; lowest result is used for Lowest Time.
- No verified result is displayed as `NO VERIFIED RESULT YET`.
- An older API is identified as `API UPDATE REQUIRED`.
- Racing, Shoot 'em Ups and Light Gun Shootout explicitly report lookup unavailable pending confirmed schemas; no guessed query is used.
- A separate Edge Function source update is included; no production deployment is performed.

## Preserved

- Existing tray-first startup, F10 global shortcut, visual theme, hotkeys, upload and submission behavior.
- No SQL migration, production data modification, website deployment or real submission.
