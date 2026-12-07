# Bridge API change: send ROM names with live Challenges

Bridge can detect which game is running in MAME, HBMAME, FinalBurn Neo and RetroArch
(MAME / HBMAME / FBNeo cores) and select the matching Challenge automatically.

It matches most reliably on the **MAME ROM short name** (for example `mspacman`). The
website already stores this per game in `public.games.mame_rom_name` (filled in by the admin
"MAME ROM Name Assistant"). The Bridge app is ready for it; the only missing piece is that the
`arcade-bridge-api` Edge Function's `challenges_list` response does not include it yet.

Until this change is deployed, Bridge falls back to comparing **game names** (the MAME window
title against the Challenge's `gameName`). That works for many games but not all, because
`gameName` must then match MAME's own description of the game.

## What to change

In the `challenges_list` action of `supabase/functions/arcade-bridge-api/index.ts`, add one
field to every Challenge object returned:

```jsonc
{
  "id": "…",
  "challengeType": "arcade",
  "gameName": "Ms. Pac-Man",
  // NEW — lower-case MAME short name from public.games.mame_rom_name, or null if unknown
  "romName": "mspacman",
  // OPTIONAL — extra accepted sets, e.g. parent plus allowed clones. Omit if not needed.
  "romNames": ["mspacman", "mspacmnf"]
}
```

Where the Challenge comes from:

| Challenge type | Table | Join to the game |
| --- | --- | --- |
| Arcade (`arcade`) | `public.competitions` | `competitions.game_id → games.id` |
| Racing, Shoot 'em Ups, Light Gun | `racing_events`, `bullet_hell_weeks`, `light_gun_shootout_challenges` | each row's game reference → `games.id` |

In practice: wherever the function already selects the game name for a Challenge, also select
`games.mame_rom_name` and return it as `romName` (trimmed and lower-cased, `null` when blank).

## Compatibility

- Older Bridge versions ignore unknown fields, so this change is safe to deploy at any time.
- No database migration is needed; the column already exists.
- When both `romName`/`romNames` and the game name are available, Bridge uses the ROM names.

## Optional follow-up

Bridge could also send the detected emulator and ROM with each submission (for example
`detectedEmulator: "MAME"`, `detectedRom: "mspacman"`) so moderators can see when a score was
submitted from a different game than the Challenge. This needs a matching API field and is not
sent today.
