# Arcade League Bridge v0.6.0 — Avalonia Preview 9

## Popup visual refinement
- Replaced the plain two-line text/joystick header with a polished neon Arcade League Bridge logo PNG featuring chrome lettering, cyan/magenta lighting and joystick ornaments. The generated asset is transparent and is included as an Avalonia resource.
- Kept all submission functionality native and interactive: screenshot preview, Challenge selector, result entry, Retake Screenshot, and Submit Score remain live controls.
- Forced the score/time input field to use a deep navy background with white text and caret. Added Fluent2 template-part overrides for pointer-over, focus and disabled states so theme state visuals cannot turn the field white.
- Removed the technical screenshot caption and the initial “Loaded N live Challenges across all competition types” message. Runtime validation, warning, retry and success messages remain available in the status area.
- Rebuilt the round Submit Score control with layered concentric rims, a red vertical gradient face, upper glass reflection, white camera iconography and illuminated outer glow to better match the supplied reference.

## Preserved from Preview 8
- Tray-first startup and the existing main setup dashboard.
- F10 registration and listener lifetime.
- Screenshot capture/retake path and preview handling.
- Live Challenge retrieval, validation, evidence upload, idempotency/retry safety and submission logic.
- No deployment, migrations or production data changes.

## Validation
- AXAML well-formedness checked.
- Named control and event-handler references checked.
- New PNG logo resource presence checked.
- Source archive integrity checked after packaging.
- .NET build could not be run in this environment because the .NET SDK is not installed; compile/runtime verification remains for the Windows test machine.
