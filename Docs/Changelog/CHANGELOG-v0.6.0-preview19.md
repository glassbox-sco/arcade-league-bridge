# Arcade League Bridge v0.6.0 — Preview 19

## Fix
- **The game no longer stays black after the popup closes.** MAME's Direct3D fullscreen is
  exclusive: when the popup takes focus, Windows minimises MAME and it stops drawing. Bridge now
  switches back to the game the same way Alt+Tab does (restoring it if minimised), and keeps
  checking for a couple of seconds until the game is back in front.

## Note
- While the popup is open over a game in exclusive fullscreen, the screen behind it is black.
  That is how exclusive fullscreen works: nothing else can be drawn over it without the game
  giving up the screen.
