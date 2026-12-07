# Arcade League Bridge API — player personal-best response update

Preview 13 can display a player's best verified result for the selected standard Arcade Challenge. The API source patch updates the already-used `arcade-bridge-api` Edge Function to include:

- `personalBestAvailable`: whether the lookup is supported for this challenge type.
- `personalBest`: the player's best verified result for that exact live Arcade competition, or `null` if the player has no verified result yet.

The lookup is private to the paired player. It uses `auth.device.player_id` resolved server-side from the hashed Bridge device token; the desktop app cannot supply another player's ID. It queries `public.scores` for the exact `competition_id` and `status = 'verified'`, sorting lowest-time events ascending and score events descending to match the existing Arcade leaderboard rule.

The supplied source/schema did not document the score columns and ranking rules for `racing_scores`, `bullet_hell_scores` or `light_gun_shootout_results`. Those challenge types are therefore explicitly marked as not yet supported by the personal-best lookup rather than querying guessed columns. Their normal challenge retrieval and submission workflows are unchanged.

No SQL migration is required. No database schema or score data is changed. The Edge Function must be updated before Preview 13 can display the Arcade personal best; an older API causes the popup to show `API UPDATE REQUIRED`.

## Deploy only when ready

1. Extract the separate `Arcade League Bridge API - Personal Best Response Update` ZIP.
2. Copy its `supabase/functions/arcade-bridge-api/index.ts` over the same file in your linked Arcade League Supabase project folder.
3. From that project folder, deploy only the existing function:

```powershell
npx.cmd supabase functions deploy arcade-bridge-api --remote=ngdfshtwxsadeuieftcz --no-verify-jwt --use-api
```

This updates the already-deployed Edge Function only. It does not run migrations, deploy website files or modify score data. Do not run this command until you intend to update the live function.
