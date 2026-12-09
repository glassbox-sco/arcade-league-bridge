# Arcade League Bridge v0.6.0 — Preview 21

## Fix: the game no longer disappears when the popup opens
- MAME minimises its fullscreen window whenever another application becomes the active window
  (window.cpp, WM_ACTIVATE). Bridge's popup used to take focus, so MAME minimised itself, the
  LaunchBox interface showed behind the popup, and the game stayed hidden afterwards.
- The popup now appears on top **without taking focus**. The game stays the active window, so it
  is not minimised and nothing needs restoring when the popup closes. Keys still go only to the
  popup (exclusive keyboard capture), and clicks on the popup do not activate it.
- The popup covers the game's monitor by sizing itself to it, rather than with a fullscreen mode
  that could activate the window.
- New setting: **Let the popup take focus from the game**. Off by default; only needed for games in
  true exclusive fullscreen (for example MAME's Direct3D video mode), where a popup that does not
  take focus would stay hidden behind the game.
