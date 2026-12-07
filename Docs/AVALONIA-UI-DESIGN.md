# Arcade League Bridge Avalonia UI — Preview 9 design notes

## Main launch window

The main launch window is the setup dashboard. It is used to verify the PC's connection, pair the machine to an Arcade League player account, and configure global and cabinet shortcuts. Tray-first mode is the default. The dashboard is not assigned to the Avalonia desktop lifetime at startup in this mode, which prevents the framework from displaying it before it can be hidden. The dashboard is assigned and shown only when the player selects Open Arcade League Bridge, Connect, or Settings from the tray.

## F10 submission popup

F10 opens the actual one-screen score-submission popup directly. It does not show an intermediate launcher or require a second click before the form appears. The popup is built from native Avalonia controls and includes:

- Ambient neon arcade-room artwork with native text branding.
- Live machine connection and Arcade League player status.
- The captured game screenshot in a CRT-style frame.
- A live Challenge selector, result input, challenge rules and submission status.
- A Retake Screenshot action inside the screenshot bezel.
- A large circular Submit Score action.

Settings and Controls do not appear on the submission popup. They remain available through the setup dashboard and tray menu.

## Layout and frame animation

The popup background, live form, and neon outline are separate visual layers. The rounded Border contains a Grid; the Viewbox and animated outline are siblings in that Grid, which guarantees the outline paints above the artwork and form without assigning multiple children to a Border. The animated outline uses a conic-gradient brush whose angle is advanced by a UI DispatcherTimer and whose visual is invalidated on every tick. The outer rounded surface clips the background and UI to the popup bounds.

The challenge information and result label use separate vertical slots so multi-line challenge details cannot collide with the result label. The Retake Screenshot button remains fully inside the CRT bezel.

## F10 and popup lifetime

The submission popup is independent of the setup dashboard and modeless/topmost so it can appear while the main window is hidden to the tray. The global shortcut listener registers the hotkey on the same native thread that creates the target HWND. Closing a popup releases that window and its screenshot resources but does not dispose the hotkey listener; the next F10 press creates a fresh popup and a new screenshot.
