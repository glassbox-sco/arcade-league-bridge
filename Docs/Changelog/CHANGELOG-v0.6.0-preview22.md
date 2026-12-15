# Arcade League Desktop Companion v0.6.0 — Preview 22

## New name: Arcade League Desktop Companion
- Arcade League Bridge is now **Arcade League Desktop Companion**: window titles, tray icon and menu,
  dashboard, pairing window, popup badge, Settings, installer and shortcuts.
- Nothing to redo after updating: the install folder, `ArcadeLeagueBridge.exe`, the settings folder
  (`%LOCALAPPDATA%\ArcadeLeagueBridge`), the pairing and the screenshot folder
  (`Pictures\Arcade League Bridge\Screenshots`) all keep their old names, so the update installs in
  place and the PC stays connected. Old "Arcade League Bridge" shortcuts are replaced.

## New: new-challenge alerts
- When the weekly challenges change over, a small pop-up appears in the bottom-right corner listing
  each new challenge: season, game, format and when it ends (up to four, then "+ N more").
- It never takes focus from a running game and closes itself after 30 seconds (it stays while the
  pointer is over it). **View on website** opens arcadeleague.uk.
- The Companion checks 20 seconds after starting, every 15 minutes, and one minute after the soonest
  live challenge ends. Only live challenges are announced; upcoming ones stay secret, as on the site.
- The first check after updating only notes the current line-up, so you aren't told about
  challenges that started days ago.
- New setting: **Pop up the new challenges when the week changes over** (on by default). It is the
  same switch as the website's Settings › Desktop Companion, one per machine: change either and the
  other follows on the next check.
- Needs the updated `arcade-bridge-api` function and `companion-challenge-alerts.sql` on the server
  for the switch to sync. With an older server the pop-up still works and the switch stays on this PC.

## Tidier Settings: one screen instead of two
- Settings and Keys & Controls are now **one Settings screen** with a menu on the left:
  **Startup & alerts**, **Shortcut & buttons** and **Games & screenshots**, plus one Save button.
- Each cabinet button row says what it does in plain words and shows its key on the button; click it
  and press the cabinet button to change it. A **Reset buttons to defaults** button is added.
- Changing the submit shortcut and then pressing Cancel no longer keeps the new shortcut.
- The dashboard has one **Settings, shortcut & buttons** button in place of the two.
