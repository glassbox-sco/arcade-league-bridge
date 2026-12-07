# Arcade League Bridge v0.6.0 — Avalonia Preview 10

## Submit Score hover and keyboard-focus glow
- Added a stronger layered pink/red neon halo around the circular Submit Score button while the pointer is over it.
- Added the same illuminated state when the button receives keyboard focus, so cabinet/keyboard navigation has a visible selection cue.
- The halo returns to its resting glow when the pointer leaves and the button no longer has focus.
- Glow is suppressed while the button is disabled, so the visual state continues to reflect whether the action is currently available.
- No submission, screenshot, challenge-selection, tray startup or global F10 logic was changed.

## Validation
- AXAML XML parsing and named control/event-handler checks passed.
- .NET compilation was not run because the .NET SDK is unavailable in the build environment; compile verification remains on the Windows test machine.
