using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ArcadeLeagueBridge.Views;

public partial class SettingsView : UserControl
{
    private readonly BridgeSettings _settings;
    private bool _capturingHotkey;

    public event EventHandler? BackRequested;
    public event EventHandler? Saved;

    // Public parameterless constructor keeps this XAML class available to Avalonia's runtime loader.
    public SettingsView() : this(BridgeSettings.Load()) { }

    public SettingsView(BridgeSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        HotkeyDisplay.Text = FormatHotkey();
        RunAtStartupCheck.IsChecked = settings.RunAtWindowsStartup;
        StartMinimizedCheck.IsChecked = settings.StartMinimizedToTray;
        NotificationsCheck.IsChecked = settings.ShowSubmissionNotifications;
        ChallengeAlertsCheck.IsChecked = settings.ChallengeAlertsEnabled;
        AutoDetectGameCheck.IsChecked = settings.AutoDetectGame;
        PopupTakesFocusCheck.IsChecked = settings.PopupTakesFocus;
        try { ScreenshotsFolderText.Text = ScreenshotCapture.GetScreenshotsDirectory(); }
        catch { ScreenshotsFolderText.Text = "Local screenshot folder will be selected when the next capture is saved."; }
    }

    private string FormatHotkey()
    {
        var parts = new List<string>();
        if (_settings.Control) parts.Add("CTRL");
        if (_settings.Alt) parts.Add("ALT");
        if (_settings.Shift) parts.Add("SHIFT");
        parts.Add(_settings.Hotkey.ToUpperInvariant());
        return string.Join(" + ", parts);
    }

    private void AssignHotkey_Click(object? sender, RoutedEventArgs e)
    {
        _capturingHotkey = true;
        HotkeyCaptureHint.Text = "Press the key combination now. Hold Ctrl, Alt and/or Shift, then press the main key.";
        HotkeyCaptureHint.Foreground = Avalonia.Media.Brush.Parse("#FFCE70");
        AssignHotkeyButton.Content = "PRESS SHORTCUT…";
        Focusable = true;
        Focus();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (!_capturingHotkey) return;
        if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift)
        {
            e.Handled = true;
            HotkeyCaptureHint.Text = "Modifier detected. Keep it held and press the main shortcut key.";
            return;
        }
        if (e.Key is Key.None or Key.DeadCharProcessed or Key.Back or Key.Tab)
        {
            e.Handled = true;
            HotkeyCaptureHint.Text = "That key cannot be used. Press a function key or another normal key combination.";
            return;
        }

        _settings.Hotkey = e.Key.ToString();
        _settings.Control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        _settings.Alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        _settings.Shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        _capturingHotkey = false;
        HotkeyDisplay.Text = FormatHotkey();
        AssignHotkeyButton.Content = "ASSIGN SHORTCUT";
        HotkeyCaptureHint.Text = $"Shortcut selected: {FormatHotkey()}. Save Settings to apply it.";
        HotkeyCaptureHint.Foreground = Avalonia.Media.Brush.Parse("#91E8A9");
        e.Handled = true;
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        _settings.RunAtWindowsStartup = RunAtStartupCheck.IsChecked == true;
        _settings.StartMinimizedToTray = StartMinimizedCheck.IsChecked == true;
        _settings.StartupPreferenceConfigured = true;
        _settings.ShowSubmissionNotifications = NotificationsCheck.IsChecked == true;
        var alertsBefore = _settings.ChallengeAlertsEnabled;
        _settings.ChallengeAlertsEnabled = ChallengeAlertsCheck.IsChecked == true;
        _settings.AutoDetectGame = AutoDetectGameCheck.IsChecked == true;
        _settings.PopupTakesFocus = PopupTakesFocusCheck.IsChecked == true;
        _settings.FirstRunCompleted = true;
        try
        {
            _settings.Save();
            SaveStatus.Text = "Settings saved.";
            SaveStatus.Foreground = Avalonia.Media.Brush.Parse("#35F078");
            Saved?.Invoke(this, EventArgs.Empty);
            if (alertsBefore != _settings.ChallengeAlertsEnabled)
                _ = SaveAlertsToWebsiteAsync(_settings.ChallengeAlertsEnabled);
        }
        catch (Exception ex)
        {
            SaveStatus.Text = $"Could not save settings: {ex.Message}";
            SaveStatus.Foreground = Avalonia.Media.Brush.Parse("#FFB45C");
        }
    }

    /// <summary>
    /// The alert switch is stored on the website too (it wins on the next check), so send the change
    /// there. Works only when this PC is paired; otherwise it stays a local setting.
    /// </summary>
    private async Task SaveAlertsToWebsiteAsync(bool enabled)
    {
        string? token;
        try { token = _settings.GetDeviceToken(); }
        catch { return; }
        if (string.IsNullOrWhiteSpace(token)) return;
        try
        {
            using var api = new BridgeApiClient();
            var result = await api.CompanionSettingsAsync(token, enabled);
            _settings.ChallengeAlertsEnabled = result.ChallengeAlerts;
            _settings.Save();
            ChallengeAlertsCheck.IsChecked = result.ChallengeAlerts;
            SaveStatus.Text = result.ChallengeAlerts
                ? "Settings saved. New-challenge alerts are on."
                : "Settings saved. New-challenge alerts are off.";
            SaveStatus.Foreground = Avalonia.Media.Brush.Parse("#35F078");
        }
        catch (Exception ex)
        {
            BridgeLog.Warn($"Could not save the new-challenge alert switch to Arcade League: {ex.Message}");
            SaveStatus.Text = $"Settings saved on this PC, but Arcade League didn't take the alert change: {ex.Message}";
            SaveStatus.Foreground = Avalonia.Media.Brush.Parse("#FFB45C");
        }
    }

    private void OpenScreenshotsFolder_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var folder = ScreenshotCapture.GetScreenshotsDirectory();
            Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SaveStatus.Text = $"Could not open the Screenshots folder: {ex.Message}";
            SaveStatus.Foreground = Avalonia.Media.Brush.Parse("#FFB45C");
        }
    }

    private void Back_Click(object? sender, RoutedEventArgs e) => BackRequested?.Invoke(this, EventArgs.Empty);
}
