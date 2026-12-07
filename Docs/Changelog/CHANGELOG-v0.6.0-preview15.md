# Arcade League Bridge v0.6.0 — Preview 15

## Automatic game detection
- When the shortcut is pressed, Bridge works out which game is running and selects its Challenge.
- Supported: MAME, HBMAME, FinalBurn Neo, and RetroArch with the MAME, HBMAME or FBNeo cores.
  - MAME / HBMAME: window title (`MAME: Ms. Pac-Man [mspacman]`), then command line.
  - FinalBurn Neo: command line (`fbneo64.exe mspacman`), then window title.
  - RetroArch: command line used by frontends, then RetroArch's network command interface
    (needs Settings › Network › Network Commands on), then content history from the current session.
- Matching uses ROM names when the Bridge API sends them (see `Docs/BRIDGE-API-ROM-NAMES.md`),
  otherwise game names.
- One match: the Challenge is selected and the popup goes straight to score entry.
  Several matches: they are marked DETECTED for the player to choose.
- Wrong-Challenge guard: if the selected Challenge is for a different game from the one detected,
  the first SUBMIT press warns and a second press confirms.
- New setting to turn detection off.

## Cabinet-friendly redesign of the submission popup
- Styled to match the Arcade League website (navy cards, cyan highlights, gold wordmark, category colours).
- Challenge drop-down replaced by a list of large cards, moved with the joystick; no drop-down to open.
- Two clear steps (1 Choose Challenge, 2 Enter Score) with the active step highlighted.
  Confirm moves to the score, Confirm again submits; Back steps back, then closes.
- Typing a number on the keyboard while on the list jumps straight to score entry.
- Number and editing keys always type into the score box, even if a cabinet button is mapped to "1".
- On-screen legend shows the actual configured cabinet keys.
- The big red SUBMIT button stays, now showing the confirm key.
- The layout scales to any screen size, including 4:3 cabinet monitors.
