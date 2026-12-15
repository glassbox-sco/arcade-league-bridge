# Arcade League Desktop Companion v0.6.0 (formerly Arcade League Bridge)

## Preview 22 — new name and new-challenge alerts

- The app is now called **Arcade League Desktop Companion**. Internal names (repository, project,
  `ArcadeLeagueBridge.exe`, settings and screenshot folders, the `arcade-bridge-api` server function)
  are unchanged so existing installs upgrade in place and stay paired.
- A corner pop-up lists the new challenges when the weekly line-up changes over, without taking
  focus from the game. Players can switch it off in Settings or on the website. See
  `Docs/Changelog/CHANGELOG-v0.6.0-preview22.md`.

The main setup dashboard remains the place to pair the PC, check the Arcade League account connection, and configure cabinet shortcuts. It starts in the system tray by default. F10 opens the independent one-screen submission popup directly.

## Preview 13 — local screenshot archive and personal best

- Every screenshot capture is saved as a permanent local file under `Pictures\Arcade League Bridge\Screenshots`.
- If the Windows Pictures folder cannot be written, Bridge falls back to `%LOCALAPPDATA%\ArcadeLeagueBridge\Screenshots` (then the app settings folder).
- The original lossless WebP/PNG file is used for the preview and upload; no crop or resize is applied.
- Retakes create additional local files. Closing the popup no longer deletes captures.
- Settings shows the resolved Screenshots folder and includes an **Open Screenshots Folder** button.
- The popup shows the paired player's best verified result for the exact selected standard Arcade Challenge. Highest score wins for High Score formats; lowest value wins for Lowest Time.
- Racing, Shoot 'em Ups and Light Gun Shootout currently report that personal-best lookup is unavailable for those types. Their score-table schemas were not present in the supplied API/schema source, so no unverified table assumptions were added.
- Personal-best data is returned only after the separate `arcade-bridge-api` Edge Function update is deployed. If an older API is still installed, the popup explicitly shows `API UPDATE REQUIRED`.

## Preserved behaviour

- Tray-first startup, global F10 shortcut, configurable cabinet controls and configurable popup close key.
- Lossless screenshot capture before showing the overlay.
- Challenge selection, result validation, proof upload, idempotent score submission and existing retry safeguards.
- Existing authentication and secure paired-device token handling.
- No website deployment, Supabase migration, production data modification or live submission is performed by preparing this package.

## API update required for Arcade personal best

The separate API source patch updates the existing `arcade-bridge-api` Edge Function to return `personalBest` and `personalBestAvailable` for each live standard Arcade Challenge. It reads only the authenticated paired player's own verified result from `public.scores` using the device's server-verified `player_id`.

No SQL migration is required. The API patch is source-only and must be deployed manually when you are ready. See `USERNAME-API-DEPLOYMENT.md`.

## Windows installer

The per-user Windows x64 installer build kit is included in `Installer/`. See `Installer/README.md`, then run `Installer/BuildInstaller.cmd` on Windows with the .NET 10 SDK and Inno Setup 6.3 or later (or Inno Setup 7) installed. The resulting Setup.exe is self-contained and does not require the .NET runtime on the target PC.

## Licence

Released under the [MIT Licence](LICENSE).

## Automatic builds

Every push to `main` is built on GitHub (see the **Actions** tab). Each successful run has a downloadable
**ArcadeLeagueBridge-win-x64-installer** file at the bottom of its page.

To publish a release players can download, change `<Version>` in `ArcadeLeagueBridge.csproj` (the only place the
version lives), commit, then push a matching tag, for example:

```
git tag v0.6.0-preview14
git push origin v0.6.0-preview14
```

The installer is then attached to a new entry on the repository's **Releases** page. Tags containing
`preview`, `beta` or `rc` are marked as pre-releases.
