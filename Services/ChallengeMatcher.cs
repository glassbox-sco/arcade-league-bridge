using System.Text;

namespace ArcadeLeagueBridge;

/// <summary>
/// Matches a detected game to live Challenges.
///
/// Best case: the Bridge API sends each Challenge's MAME ROM name (games.mame_rom_name),
/// and the detected ROM must match it exactly. Until the API sends ROM names, Bridge
/// falls back to comparing game names ("Ms. Pac-Man" from the MAME window title against
/// the Challenge's game name), ignoring punctuation and bracketed set details such as
/// "(US set 1)".
/// </summary>
internal static class ChallengeMatcher
{
    internal sealed record MatchResult(IReadOnlyList<BridgeChallenge> Matches, bool ByRomName);

    public static MatchResult Match(DetectedGame? game, IReadOnlyList<BridgeChallenge> challenges)
    {
        if (game is null) return new MatchResult([], false);

        var byRom = game.HasRom
            ? challenges.Where(challenge => challenge.AllRomNames.Contains(game.RomName!, StringComparer.OrdinalIgnoreCase)).ToList()
            : [];
        if (byRom.Count > 0) return new MatchResult(byRom, true);

        // Name fallback only for Challenges that carry no ROM data, so an explicit ROM list
        // on the server always wins over a loose name comparison.
        var byName = challenges
            .Where(challenge => challenge.AllRomNames.Count == 0 && NamesMatch(game, challenge))
            .ToList();
        return new MatchResult(byName, false);
    }

    /// <summary>
    /// True when Bridge is confident the selected Challenge is for a different game from
    /// the one detected, so the player should confirm before submitting.
    /// </summary>
    public static bool IsMismatch(DetectedGame? game, BridgeChallenge challenge)
    {
        if (game is null) return false;
        if (game.HasRom && challenge.AllRomNames.Count > 0)
            return !challenge.AllRomNames.Contains(game.RomName!, StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(game.GameTitle) && !game.HasRom) return false;
        if (string.IsNullOrWhiteSpace(challenge.GameTitle)) return false;
        return !NamesMatch(game, challenge);
    }

    private static bool NamesMatch(DetectedGame game, BridgeChallenge challenge)
    {
        var challengeName = Normalise(challenge.GameTitle);
        if (challengeName.Length == 0) return false;
        if (!string.IsNullOrWhiteSpace(game.GameTitle) && Normalise(game.GameTitle!) == challengeName) return true;
        // Simple names often equal the ROM name: "galaga" == "Galaga", "dkong" != "Donkey Kong".
        return game.HasRom && string.Equals(game.RomName, challengeName.Replace(" ", string.Empty), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>"The Ms. Pac-Man (US set 1)" → "ms pac man".</summary>
    internal static string Normalise(string value)
    {
        var builder = new StringBuilder(value.Length);
        var depth = 0;
        foreach (var raw in value.ToLowerInvariant())
        {
            if (raw is '(' or '[') { depth++; continue; }
            if (raw is ')' or ']') { depth = Math.Max(0, depth - 1); continue; }
            if (depth > 0) continue;
            if (raw == '&') { builder.Append(" and "); continue; }
            builder.Append(char.IsLetterOrDigit(raw) ? raw : ' ');
        }
        var words = builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (words.Count > 1 && words[0] == "the") words.RemoveAt(0);
        return string.Join(' ', words);
    }
}
