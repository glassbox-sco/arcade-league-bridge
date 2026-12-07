# Arcade League Bridge v0.6.0 — Avalonia Preview 11

## Submit Score hover/focus glow fix
- Fixed the cause of the missing hover glow: the submit button was disabled whenever the result field was empty or invalid, and disabled Avalonia buttons do not receive normal pointer/focus interaction.
- The Submit Score button now remains interactive while idle, including before a result is entered. Its click handler reports missing connection, challenge selection, and invalid result details before any upload or submission is attempted.
- The glow now depends on pointer hover or keyboard focus, not form validity.
- Strengthened the active neon halo with a brighter white-pink ring and three layered red/pink glow shadows.
- Removed the 60% disabled opacity that was washing out the button artwork. The button remains full-colour during idle/validation states and is disabled only while submitting or after a confirmed success.
- Cabinet confirm now submits from the Submit button only when it has keyboard focus, preventing an unrelated focused control from triggering submission just because the button is kept interactive.

## Preserved
- Preview 10 artwork, logo, screenshot preview, challenge selection, score/time validation and evidence upload flow.
- Tray-first startup, global F10 handling and existing pairing/settings flows.

## Validation
- AXAML XML parsed successfully.
- C# source changes and event-handler names were inspected.
- .NET compilation was not run because the .NET SDK is unavailable in this environment; compile verification remains on the Windows test machine.
