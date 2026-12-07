# v0.6.0 — Avalonia UI Preview 1

- Began migration from WPF to Avalonia 12.2.0 on .NET 10.
- Reworked the dashboard, submission popup, Settings page and Keys & Controls page into one matching neon arcade visual system.
- Added a large circular red Submit Score button to the dashboard and a second oversized circular Submit Score button overlapping the lower edge of the submission panel.
- Added rounded transparent window frames with a slowly rotating conic rainbow neon border (red, orange, green, cyan, blue, purple and pink).
- Added paired-machine and canonical Arcade League username display to the dashboard and submission popup. The main dashboard refreshes the pair status on launch.
- Retained the existing Bridge API client, four-category Challenge selector, screenshot upload, idempotent submission safety, score formatting, device pairing and local settings layout.
- Added a close action to the pairing dialog.
- Fixed the native global-hotkey service field initialization for the Avalonia target.
- This preview is Windows 10/11 first. Linux and macOS screenshot, global shortcut and secure credential backends are not implemented yet.
