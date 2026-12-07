# Arcade League Bridge v0.6.0 — Preview 14 (code review fixes)

## Fixes
- **Single instance.** Launching Bridge a second time (e.g. Start menu while the startup copy is in the tray) now brings the running copy forward instead of starting a second copy that fails to register F10 with a misleading "another application owns this shortcut" error.
- **Captures the monitor the game is on**, not always the primary monitor (multi-monitor cabinets / desk setups).
- **Per-monitor DPI awareness** declared in `app.manifest`, so captures on scaled displays (4K at 150% etc.) are full resolution and not cropped.
- **No UI freeze on F10.** Pixels are still grabbed before the popup appears, but encoding/saving now runs on a background thread. Only one encoder runs (lossless WebP at effort 70, PNG only as a fallback) instead of always encoding both PNG and max-effort WebP.
- **15 MB upload limit.** If a lossless capture is over the server's 15 MB limit (busy 4K screens), a high-quality JPEG is saved instead of the upload being rejected.
- **Fullscreen game capture (GPU).** Screenshots now use the DXGI Desktop Duplication API (the same method as OBS "Display Capture"), which reads the frame from the graphics card. This captures fullscreen DirectX, OpenGL and Vulkan games and emulators that the old GDI method saved as solid black. It picks the graphics adapter that owns the game's monitor (hybrid-GPU laptops) and turns rotated/portrait cabinet screens the right way up. GDI remains as an automatic fallback (e.g. Remote Desktop).
- **Game refocus.** When the popup closes, Bridge brings the game window back to the front (fullscreen games minimise when the popup takes focus), so cabinet players don't need Alt+Tab.
- **Black-screen warning.** Exclusive-fullscreen games capture as solid black with GDI; the popup now warns the player and tells them to switch to borderless/windowed and press RETAKE.
- **F10 during Retake** no longer opens a second popup.
- **Time entry** accepts `1:32.35` and `1:01:32.35` as well as plain seconds `92.35`.
- **Pairing window** no longer deletes a working pairing when the server returns an unexpected status; it keeps it and asks the player to retry.
- **More shortcut keys**: Pause, Scroll Lock, numpad operators and punctuation keys now register. A bare F12 (reserved by Windows) gives a clear message.
- **Corrupt settings.json** is copied to `settings.json.corrupt-<timestamp>` instead of being silently overwritten.
- About box reads the version from the assembly instead of a hard-coded "Preview 9".

Version numbers in the `.csproj` and `Installer/ArcadeLeagueBridge.iss` have not been bumped.
