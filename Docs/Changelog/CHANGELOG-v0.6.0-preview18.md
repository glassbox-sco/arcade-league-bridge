# Arcade League Bridge v0.6.0 — Preview 18

## Fixes
- **ESC no longer quits the game behind the popup.** While the popup is the active window, Bridge
  now takes the keyboard exclusively, so keys reach only Bridge. Before, MAME (which reads the
  keyboard even in the background) and frontend exit hotkeys (such as LaunchBox's ESC script) also
  received them, so ESC quit the game and typed numbers could insert coins or press Start.
  Alt and Windows-key combinations (Alt+Tab, Alt+F4) still work normally.
- **Closing the popup returns to the game, not the LaunchBox window.** Bridge now hands the
  foreground back to the game while the popup is still open; once it has closed, Windows picks
  the next window itself and no longer lets Bridge choose.
- After RETAKE, the popup is brought back in front of the game.
