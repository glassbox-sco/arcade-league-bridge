using System.Text.Json;

namespace ArcadeLeagueBridge;

public sealed class BridgeSettings
{
    public string Hotkey { get; set; } = "F10";
    public bool Control { get; set; }
    public bool Alt { get; set; }
    public bool Shift { get; set; }

    public bool FirstRunCompleted { get; set; }
    public bool RunAtWindowsStartup { get; set; }
    public bool StartMinimizedToTray { get; set; } = true;
    // Distinguishes a user's deliberate startup choice from the old Preview 6 default (false).
    public bool StartupPreferenceConfigured { get; set; }
    public bool ShowSubmissionNotifications { get; set; } = true;

    public string CabinetPreviousKey { get; set; } = "Up";
    public string CabinetNextKey { get; set; } = "Down";
    public string CabinetConfirmKey { get; set; } = "Enter";
    public string CabinetBackKey { get; set; } = "Escape";
    public string CabinetRetakeKey { get; set; } = "R";
    public string CabinetRefreshKey { get; set; } = "F5";
    /// <summary>Detect the running MAME/HBMAME/FBNeo/RetroArch game and pick its Challenge automatically.</summary>
    public bool AutoDetectGame { get; set; } = true;
    /// <summary>
    /// False (default): the popup appears on top without taking focus, so the game keeps running
    /// and MAME does not minimise itself. True: the popup takes focus; only needed for games in
    /// exclusive fullscreen, which would otherwise hide the popup.
    /// </summary>
    public bool PopupTakesFocus { get; set; }
    /// <summary>RetroArch network command port (network_cmd_port in retroarch.cfg).</summary>
    public int RetroArchNetworkPort { get; set; } = 55355;

    /// <summary>
    /// Pop up the new challenges when the weekly line-up changes over. The same switch is on the
    /// website (Settings › Desktop Companion); each challenge list from the server brings its value.
    /// </summary>
    public bool ChallengeAlertsEnabled { get; set; } = true;
    /// <summary>Fingerprint of the live challenge line-up last seen; null until the first check.</summary>
    public string? LastChallengeSetKey { get; set; }
    /// <summary>Challenges already announced ("type:id"), so each one pops up only once.</summary>
    public List<string> AnnouncedChallengeKeys { get; set; } = [];

    public string? ProtectedDeviceToken { get; set; }
    public string? DeviceId { get; set; }
    public string? DeviceName { get; set; }
    // Filled only from the authenticated Bridge API response backed by profiles.username.
    // Never infer a player's username from their email address or machine name.
    public string? PlayerDisplayName { get; set; }
    public string? LastChallengeKey { get; set; }
    public string? PendingSubmissionJson { get; set; }

    public void SetDeviceToken(string token) => ProtectedDeviceToken = BridgeSecretProtection.ProtectToBase64(token);

    public string? GetDeviceToken()
    {
        if (string.IsNullOrWhiteSpace(ProtectedDeviceToken)) return null;
        return BridgeSecretProtection.UnprotectFromBase64(ProtectedDeviceToken);
    }

    public void ClearDevice()
    {
        ProtectedDeviceToken = null;
        DeviceId = null;
        DeviceName = null;
        PlayerDisplayName = null;
    }

    internal BridgePendingSubmission? GetPendingSubmission()
    {
        if (string.IsNullOrWhiteSpace(PendingSubmissionJson)) return null;
        try { return JsonSerializer.Deserialize<BridgePendingSubmission>(PendingSubmissionJson); }
        catch (JsonException) { return null; }
    }

    internal void SavePendingSubmission(BridgeChallenge challenge, string resultValue, string proofPath, Guid idempotencyKey, string? screenshotPath)
    {
        PendingSubmissionJson = JsonSerializer.Serialize(new BridgePendingSubmission
        {
            DeviceId = DeviceId ?? string.Empty,
            ChallengeJson = JsonSerializer.Serialize(challenge),
            ResultValue = resultValue,
            ProofPath = proofPath,
            IdempotencyKey = idempotencyKey.ToString("D"),
            ScreenshotPath = screenshotPath
        });
        Save();
    }

    internal void ClearPendingSubmission() => PendingSubmissionJson = null;

    public static string SettingsDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ArcadeLeagueBridge");

    public static string SettingsPath => Path.Combine(SettingsDirectory, "settings.json");

    public static BridgeSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return new BridgeSettings();
            return JsonSerializer.Deserialize<BridgeSettings>(File.ReadAllText(SettingsPath)) ?? new BridgeSettings();
        }
        catch (JsonException)
        {
            // Keep the damaged file for diagnosis instead of silently overwriting it
            // (and the player's pairing and pending retry) on the next save.
            try { File.Copy(SettingsPath, SettingsPath + $".corrupt-{DateTime.Now:yyyyMMdd-HHmmss}", overwrite: true); } catch { }
            return new BridgeSettings();
        }
        catch { return new BridgeSettings(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(SettingsDirectory);
        var temp = SettingsPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, SettingsPath, overwrite: true);
    }
}

internal sealed class BridgePendingSubmission
{
    public string DeviceId { get; set; } = string.Empty;
    public string ChallengeJson { get; set; } = string.Empty;
    public string ResultValue { get; set; } = string.Empty;
    public string ProofPath { get; set; } = string.Empty;
    public string IdempotencyKey { get; set; } = string.Empty;
    public string? ScreenshotPath { get; set; }

    public BridgeChallenge? GetChallenge()
    {
        try { return JsonSerializer.Deserialize<BridgeChallenge>(ChallengeJson); }
        catch (JsonException) { return null; }
    }
}
