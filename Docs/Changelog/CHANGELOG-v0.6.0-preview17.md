# Arcade League Bridge v0.6.0 — Preview 17

## Fixes
- The main window's title bar showed "Avalonia Preview 9"; it now shows the real version.
- The submission popup is now forced in front of fullscreen games (MAME, RetroArch). Windows
  can refuse a normal activation while a fullscreen game holds the foreground, which could leave
  the popup hidden behind the game.
- If F10 fails (capture error, popup error), Bridge now opens its window with the error instead
  of failing silently.
- A capture that hangs (unresponsive graphics driver) now times out after 20 seconds instead of
  blocking every later F10 press.

## Diagnostics
- New diagnostic log at `%LOCALAPPDATA%\ArcadeLeagueBridge\Logs\bridge.log`, opened from the
  tray menu (**Open Diagnostic Log**). It records start-up, shortcut registration, each shortcut
  press, the window in front, the capture method and timing, game detection, and whether the
  popup reached the front. No tokens or other secrets are logged.
- Unexpected errors are logged, and UI errors no longer close the tray app.
