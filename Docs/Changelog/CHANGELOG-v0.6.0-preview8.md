# Arcade League Bridge v0.6.0 — Avalonia Preview 8

## Popup polish and layout correctness
- Corrected the popup visual tree so the rounded Border has exactly one child Grid; the Viewbox and animated neon outline are layered siblings inside that Grid.
- Kept the neon outline above the complete artwork and UI, with a visible conic-gradient glow and a smoother, more noticeable rotation tick.
- Enlarged and repositioned Retake Screenshot so it sits fully inside the CRT bezel.
- Separated Challenge details from the result label/input to prevent multi-line metadata from colliding with the form.
- Kept Settings and Controls off the submission popup; they remain in the setup dashboard and tray menu.

## True tray-first startup
- Corrected startup handling: Avalonia's classic desktop lifetime automatically shows its assigned MainWindow. In tray-first mode, the setup dashboard is now deliberately left unassigned at startup and is assigned only when the player opens it from the tray.
- Tray Connect and Settings commands explicitly open the setup dashboard before navigating.
- F10 continues to open the independent submission popup while the setup dashboard remains hidden.

## Preserved behaviour
- Global F10 registration remains on the native listener thread that owns its target window.
- Closing the popup does not dispose the hotkey listener; reopening captures a fresh screenshot.
- Existing challenge retrieval, evidence upload, result validation, idempotency/retry handling, and score submission logic are unchanged.
- No production data, deployment, or Supabase migrations were touched.

## Validation
- AXAML XML well-formedness and single-child Border structure checked.
- Event handler and named control references checked against code-behind.
- Source archive integrity checked after packaging.
- .NET compilation could not be run here because the .NET SDK is unavailable; Windows build/runtime verification is still required.
