# Arcade League Bridge v0.6.0 – Avalonia Preview 3

## Compile fixes
- Replaced the WPF-style `Key.DeadChar` reference with Avalonia's `Key.DeadCharProcessed`.
- Imported `Avalonia.Controls` for `ShutdownMode` and `WindowState`.
- Used Avalonia's attached tooltip API (`ToolTip.SetTip`) rather than a WPF-style CLR property.
- Removed unused modifier capture fields; shortcut modifier state is taken from Avalonia `KeyModifiers`.

No API, database, pairing, screenshot, or submission behaviour was intentionally changed.

## Runtime XAML loader compatibility
- Added public parameterless constructors to `MainWindow`, `PairingWindow`, `SubmissionWindow`, `DashboardView`, `SettingsView`, and `ControlsView` so Avalonia's runtime XAML loader can resolve each XAML-backed class.
- Each parameterless constructor delegates to the existing constructor and loads local settings; `SubmissionWindow` uses an empty screenshot path only for the loader-compatible default construction path.
- Existing application code continues to use the explicit settings/screenshot constructors. No API, database, pairing, screenshot capture, or submission flow was intentionally changed.
