using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace ArcadeLeagueBridge;

public partial class PairingWindow : Window
{
    private readonly BridgeSettings _settings;
    private readonly BridgeApiClient _api = new();
    private readonly DispatcherTimer _pollTimer;
    private string? _pendingToken;
    private DateTimeOffset? _expiresAt;
    private bool _busy;
    private bool _closed;
    private bool _isConnected;
    private readonly RainbowFrameAnimator _rainbow;

    public bool DeviceUpdated { get; private set; }

    // Public parameterless constructor keeps this XAML class available to Avalonia's runtime loader.
    public PairingWindow() : this(BridgeSettings.Load()) { }

    public PairingWindow(BridgeSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        _rainbow = new RainbowFrameAnimator(NeonFrame, 0.045);
        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _pollTimer.Tick += PollTimer_Tick;
        Opened += PairingWindow_Opened;
        Closed += (_, _) =>
        {
            _closed = true;
            _pollTimer.Stop();
            _rainbow.Dispose();
            _api.Dispose();
        };
    }

    private async void PairingWindow_Opened(object? sender, EventArgs e)
        => await CheckExistingConnectionOrStartAsync();

    private async Task CheckExistingConnectionOrStartAsync()
    {
        SetBusy(true);
        try
        {
            var savedToken = _settings.GetDeviceToken();
            if (!string.IsNullOrWhiteSpace(savedToken))
            {
                var status = await _api.GetPairingStatusAsync(savedToken);
                if (status.Status == "paired")
                {
                    _isConnected = true;
                    _settings.DeviceId = status.DeviceId ?? _settings.DeviceId;
                    _settings.DeviceName = status.DeviceName ?? _settings.DeviceName ?? Environment.MachineName;
                    _settings.PlayerDisplayName = status.PlayerUsername ?? _settings.PlayerDisplayName;
                    try { _settings.Save(); DeviceUpdated = true; } catch { }
                    PairingCodeText.Text = "CONNECTED";
                    ExpiryText.Text = string.Empty;
                    StatusText.Text = $"This PC is connected to Arcade League as {_settings.PlayerDisplayName ?? "your player account"}. Machine: {_settings.DeviceName}. You can revoke it in Account Settings.";
                    RetryButton.IsEnabled = false;
                    _pendingToken = null;
                    return;
                }

                if (status.Status is "revoked" or "invalid")
                {
                    _settings.ClearDevice();
                    _settings.Save();
                    DeviceUpdated = true;
                    StatusText.Text = "The previous machine connection is no longer active. Starting a new pairing request…";
                }
                else
                {
                    // Any other status (pending, a server hiccup, a future status value) is
                    // not proof the pairing is gone. Keep the saved credential and let the
                    // player retry rather than silently forcing them to pair again.
                    PairingCodeText.Text = "CHECK FAILED";
                    ExpiryText.Text = string.Empty;
                    StatusText.Text = $"Arcade League returned an unexpected connection status ('{status.Status}'). Your existing connection has been kept. Close this window and try again shortly.";
                    RetryButton.IsEnabled = false;
                    return;
                }
            }

            await StartNewPairingAsync();
        }
        catch (Exception ex)
        {
            ShowApiFailure(ex);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task StartNewPairingAsync()
    {
        _pollTimer.Stop();
        _pendingToken = null;
        PairingCodeText.Text = "--------";
        ExpiryText.Text = "Preparing secure pairing…";
        StatusText.Text = "Requesting a one-time pairing code from Arcade League…";
        RetryButton.IsEnabled = false;

        var pairing = await _api.StartPairingAsync(Environment.MachineName);
        _pendingToken = pairing.DeviceToken;
        _expiresAt = pairing.ExpiresAt;
        PairingCodeText.Text = pairing.PairingCode;
        ExpiryText.Text = $"Expires at {pairing.ExpiresAt.ToLocalTime():HH:mm:ss} · valid for 10 minutes";
        StatusText.Text = "Waiting for you to approve this machine in Arcade League Account Settings…";
        _pollTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(pairing.PollIntervalSeconds, 2, 10));
        _pollTimer.Start();
        RetryButton.IsEnabled = true;
    }

    private async void PollTimer_Tick(object? sender, EventArgs e)
    {
        if (_busy || _closed || string.IsNullOrWhiteSpace(_pendingToken)) return;
        if (_expiresAt.HasValue && DateTimeOffset.UtcNow >= _expiresAt.Value)
        {
            _pollTimer.Stop();
            ExpiryText.Text = "This pairing code has expired.";
            StatusText.Text = "Start a new pairing request and enter the new code in Account Settings.";
            RetryButton.IsEnabled = true;
            return;
        }

        _busy = true;
        try
        {
            var result = await _api.GetPairingStatusAsync(_pendingToken);
            switch (result.Status)
            {
                case "paired":
                    _pollTimer.Stop();
                    _settings.SetDeviceToken(_pendingToken);
                    _settings.DeviceId = result.DeviceId;
                    _settings.DeviceName = result.DeviceName ?? Environment.MachineName;
                    _settings.PlayerDisplayName = result.PlayerUsername ?? _settings.PlayerDisplayName;
                    _settings.Save();
                    DeviceUpdated = true;
                    _isConnected = true;
                    PairingCodeText.Text = "CONNECTED";
                    ExpiryText.Text = string.Empty;
                    StatusText.Text = $"Machine connected successfully as {_settings.PlayerDisplayName ?? "your Arcade League account"}. You can now close this window.";
                    RetryButton.IsEnabled = false;
                    _pendingToken = null;
                    break;
                case "expired":
                    _pollTimer.Stop();
                    ExpiryText.Text = "This pairing code has expired.";
                    StatusText.Text = "Start a new pairing request and enter the new code in Account Settings.";
                    RetryButton.IsEnabled = true;
                    _pendingToken = null;
                    break;
                case "revoked":
                case "invalid":
                    _pollTimer.Stop();
                    _settings.ClearDevice();
                    _settings.Save();
                    DeviceUpdated = true;
                    ExpiryText.Text = string.Empty;
                    StatusText.Text = "This machine token is no longer valid. Start a new pairing request.";
                    RetryButton.IsEnabled = true;
                    _pendingToken = null;
                    break;
                default:
                    StatusText.Text = "Waiting for approval in Arcade League Account Settings…";
                    break;
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Waiting for Arcade League… {ex.Message}";
        }
        finally
        {
            _busy = false;
        }
    }

    private async void Retry_Click(object? sender, RoutedEventArgs e)
    {
        if (_busy || _isConnected) return;
        SetBusy(true);
        try { await StartNewPairingAsync(); }
        catch (Exception ex) { ShowApiFailure(ex); }
        finally { SetBusy(false); }
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close(_isConnected);

    private void OpenSettings_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://arcadeleague.uk/settings.html") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Could not open Account Settings: {ex.Message}";
        }
    }

    private void ShowApiFailure(Exception ex)
    {
        PairingCodeText.Text = "NOT READY";
        ExpiryText.Text = string.Empty;
        StatusText.Text = $"Could not contact the Arcade League Bridge API. {ex.Message} Check the internet connection and try again. If the problem continues, contact Arcade League support.";
        RetryButton.IsEnabled = true;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        OpenSettingsButton.IsEnabled = !busy;
        RetryButton.IsEnabled = !busy && !_isConnected && (string.IsNullOrWhiteSpace(_pendingToken) || !_pollTimer.IsEnabled);
    }
}
