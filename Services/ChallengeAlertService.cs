using Avalonia.Threading;

namespace ArcadeLeagueBridge;

/// <summary>
/// Watches the live challenge line-up and pops up the new challenges when the week changes over.
/// Checks shortly after start-up, every 15 minutes, and a minute after the soonest challenge ends.
/// Only challenges that are live are ever sent by the server (upcoming ones stay secret), so every
/// challenge announced can be played straight away.
/// </summary>
internal sealed class ChallengeAlertService : IDisposable
{
    private static readonly TimeSpan FirstCheckDelay = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan RegularInterval = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan AfterChangeDelay = TimeSpan.FromMinutes(1);

    private readonly BridgeSettings _settings;
    private readonly Action<IReadOnlyList<BridgeChallenge>> _showAlert;
    private readonly DispatcherTimer _regularTimer;
    private readonly DispatcherTimer _changeTimer;
    private bool _checking;
    private bool _disposed;

    public ChallengeAlertService(BridgeSettings settings, Action<IReadOnlyList<BridgeChallenge>> showAlert)
    {
        _settings = settings;
        _showAlert = showAlert;
        _regularTimer = new DispatcherTimer { Interval = FirstCheckDelay };
        _regularTimer.Tick += async (_, _) =>
        {
            _regularTimer.Interval = RegularInterval;
            await CheckNowAsync();
        };
        _changeTimer = new DispatcherTimer();
        _changeTimer.Tick += async (_, _) =>
        {
            _changeTimer.Stop();
            await CheckNowAsync();
        };
    }

    public void Start() => _regularTimer.Start();

    /// <summary>Fetches the live challenges and announces any that are new. Safe to call at any time.</summary>
    public async Task CheckNowAsync()
    {
        if (_checking || _disposed) return;
        string? token;
        try { token = _settings.GetDeviceToken(); }
        catch { return; }
        if (string.IsNullOrWhiteSpace(token)) return;

        _checking = true;
        try
        {
            using var api = new BridgeApiClient();
            var result = await api.GetLiveChallengesAsync(token);
            if (_disposed) return;
            Process(result);
            ScheduleNextChange(result.NextChangeAt);
        }
        catch (Exception ex)
        {
            // Offline or the server is busy: try again at the next regular check.
            BridgeLog.Warn($"New-challenge check failed: {ex.Message}");
        }
        finally
        {
            _checking = false;
        }
    }

    private void Process(ChallengeListResult result)
    {
        // The website switch wins: the server sends this machine's setting with every list.
        var alertsChanged = result.ChallengeAlerts.HasValue && result.ChallengeAlerts.Value != _settings.ChallengeAlertsEnabled;
        if (alertsChanged)
            _settings.ChallengeAlertsEnabled = result.ChallengeAlerts!.Value;

        var live = result.Challenges
            .Where(c => !string.IsNullOrWhiteSpace(c.ChallengeType) && !string.IsNullOrWhiteSpace(c.ChallengeIdOrId))
            .GroupBy(c => c.SelectionKey)
            .Select(g => g.First())
            .ToList();
        var liveKeys = live.Select(c => c.SelectionKey).ToHashSet(StringComparer.Ordinal);
        var setKey = string.Join("|", liveKeys.OrderBy(k => k, StringComparer.Ordinal));

        var firstCheck = _settings.LastChallengeSetKey is null;
        var changed = !string.Equals(setKey, _settings.LastChallengeSetKey, StringComparison.Ordinal);
        var announced = new HashSet<string>(_settings.AnnouncedChallengeKeys ?? [], StringComparer.Ordinal);
        var fresh = live.Where(c => !announced.Contains(c.SelectionKey)).ToList();

        if (changed && !firstCheck && fresh.Count > 0)
        {
            if (_settings.ChallengeAlertsEnabled)
            {
                BridgeLog.Info($"New challenges live: {string.Join(", ", fresh.Select(c => c.SelectionKey))}.");
                _showAlert(fresh);
            }
            else
            {
                BridgeLog.Info($"{fresh.Count} new challenge(s) live; alerts are switched off.");
            }
        }
        else if (firstCheck)
        {
            // First check after installing this version: remember the current line-up quietly so
            // players aren't told about challenges that started days ago.
            BridgeLog.Info($"New-challenge alerts ready ({live.Count} live challenge(s) noted).");
        }

        if (!changed && !firstCheck && !alertsChanged) return;

        // Only live keys are kept, so the list never grows beyond the current line-up.
        _settings.LastChallengeSetKey = setKey;
        _settings.AnnouncedChallengeKeys = liveKeys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        try { _settings.Save(); }
        catch (Exception ex) { BridgeLog.Warn($"Could not save the new-challenge state: {ex.Message}"); }
    }

    private void ScheduleNextChange(DateTimeOffset? nextChangeAt)
    {
        _changeTimer.Stop();
        if (nextChangeAt is null) return;
        var wait = nextChangeAt.Value - DateTimeOffset.UtcNow + AfterChangeDelay;
        // The regular 15-minute check covers anything further away.
        if (wait <= TimeSpan.Zero || wait >= RegularInterval) return;
        _changeTimer.Interval = wait;
        _changeTimer.Start();
    }

    public void Dispose()
    {
        _disposed = true;
        _regularTimer.Stop();
        _changeTimer.Stop();
    }
}
