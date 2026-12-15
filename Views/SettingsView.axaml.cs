using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace ArcadeLeagueBridge.Views;

/// <summary>
/// The one Settings screen. Preview 22 merged the old Settings and Keys &amp; Controls pages into
/// three sections (Startup &amp; alerts, Shortcut &amp; buttons, Games &amp; screenshots) with one Save.
/// </summary>
public partial class SettingsView : UserControl
{
    public enum Section { General, Controls, Capture }

    private static readonly IBrush Muted = Brush.Parse("#91A7C5");
    private static readonly IBrush Waiting = Brush.Parse("#FFCE70");
    private static readonly IBrush Good = Brush.Parse("#35F078");
    private static readonly IBrush Problem = Brush.Parse("#FFB45C");

    private static readonly (string Property, string Default)[] CabinetDefaults =
    [
        (nameof(BridgeSettings.CabinetPreviousKey), "Up"),
        (nameof(BridgeSettings.CabinetNextKey), "Down"),
        (nameof(BridgeSettings.CabinetConfirmKey), "Enter"),
        (nameof(BridgeSettings.CabinetBackKey), "Escape"),
        (nameof(BridgeSettings.CabinetRetakeKey), "R"),
        (nameof(BridgeSettings.CabinetRefreshKey), "F5"),
    ];

    private readonly BridgeSettings _settings;
    private readonly Dictionary<string, string> _cabinet = new(StringComparer.Ordinal);
    private string _hotkey;
    private bool _control, _alt, _shift;

    /// <summary>What the next key press assigns: "hotkey", a cabinet property name, or nothing.</summary>
    private string? _captureTarget;

    public event EventHandler? BackRequested;
    public event EventHandler? Saved;

    // Public parameterless constructor keeps this XAML class available to Avalonia's runtime loader.
    public SettingsView() : this(BridgeSettings.Load()) { }

    public SettingsView(BridgeSettings settings, Section section = Section.General)
    {
        InitializeComponent();
        _settings = settings;

        RunAtStartupCheck.IsChecked = settings.RunAtWindowsStartup;
        StartMinimizedCheck.IsChecked = settings.StartMinimizedToTray;
        ChallengeAlertsCheck.IsChecked = settings.ChallengeAlertsEnabled;
        NotificationsCheck.IsChecked = settings.ShowSubmissionNotifications;
        AutoDetectGameCheck.IsChecked = settings.AutoDetectGame;
        PopupTakesFocusCheck.IsChecked = settings.PopupTakesFocus;

        _hotkey = settings.Hotkey;
        (_control, _alt, _shift) = (settings.Control, settings.Alt, settings.Shift);
        _cabinet[nameof(BridgeSettings.CabinetPreviousKey)] = settings.CabinetPreviousKey;
        _cabinet[nameof(BridgeSettings.CabinetNextKey)] = settings.CabinetNextKey;
        _cabinet[nameof(BridgeSettings.CabinetConfirmKey)] = settings.CabinetConfirmKey;
        _cabinet[nameof(BridgeSettings.CabinetBackKey)] = settings.CabinetBackKey;
        _cabinet[nameof(BridgeSettings.CabinetRetakeKey)] = settings.CabinetRetakeKey;
        _cabinet[nameof(BridgeSettings.CabinetRefreshKey)] = settings.CabinetRefreshKey;
        UpdateKeyLabels();

        try { ScreenshotsFolderText.Text = ScreenshotCapture.GetScreenshotsDirectory(); }
        catch { ScreenshotsFolderText.Text = "The screenshot folder is chosen when the next capture is saved."; }

        ShowSection(section);
    }

    // ---- Sections ----

    public void ShowSection(Section section)
    {
        CancelCapture();
        GeneralSection.IsVisible = section == Section.General;
        ControlsSection.IsVisible = section == Section.Controls;
        CaptureSection.IsVisible = section == Section.Capture;
        GeneralTab.Classes.Set("selected", section == Section.General);
        ControlsTab.Classes.Set("selected", section == Section.Controls);
        CaptureTab.Classes.Set("selected", section == Section.Capture);
    }

    private void GeneralTab_Click(object? sender, RoutedEventArgs e) => ShowSection(Section.General);
    private void ControlsTab_Click(object? sender, RoutedEventArgs e) => ShowSection(Section.Controls);
    private void CaptureTab_Click(object? sender, RoutedEventArgs e) => ShowSection(Section.Capture);

    // ---- Key capture (submit shortcut and cabinet buttons) ----

    private void BeginCapture(string target, string prompt)
    {
        _captureTarget = target;
        UpdateKeyLabels();
        SetStatus(prompt, Waiting);
        Focusable = true;
        Focus();
    }

    private void CancelCapture()
    {
        if (_captureTarget is null) return;
        _captureTarget = null;
        UpdateKeyLabels();
    }

    private void AssignHotkey_Click(object? sender, RoutedEventArgs e)
        => BeginCapture("hotkey", "Press your new shortcut now. Hold Ctrl, Alt or Shift if you want them, then press the main key.");

    private void BeginCabinet(string property)
        => BeginCapture(property, "Press the cabinet button now.");

    private void Previous_Click(object? s, RoutedEventArgs e) => BeginCabinet(nameof(BridgeSettings.CabinetPreviousKey));
    private void Next_Click(object? s, RoutedEventArgs e) => BeginCabinet(nameof(BridgeSettings.CabinetNextKey));
    private void Confirm_Click(object? s, RoutedEventArgs e) => BeginCabinet(nameof(BridgeSettings.CabinetConfirmKey));
    private void BackKey_Click(object? s, RoutedEventArgs e) => BeginCabinet(nameof(BridgeSettings.CabinetBackKey));
    private void Retake_Click(object? s, RoutedEventArgs e) => BeginCabinet(nameof(BridgeSettings.CabinetRetakeKey));
    private void Refresh_Click(object? s, RoutedEventArgs e) => BeginCabinet(nameof(BridgeSettings.CabinetRefreshKey));

    private void ResetButtons_Click(object? sender, RoutedEventArgs e)
    {
        CancelCapture();
        foreach (var (property, value) in CabinetDefaults) _cabinet[property] = value;
        UpdateKeyLabels();
        SetStatus("Cabinet buttons set back to the defaults. Save to keep them.", Muted);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (_captureTarget is null) return;
        e.Handled = true;

        if (_captureTarget == "hotkey")
        {
            if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift)
            {
                SetStatus("Keep holding it and press the main key.", Waiting);
                return;
            }
            if (e.Key is Key.None or Key.DeadCharProcessed or Key.Back or Key.Tab)
            {
                SetStatus("That key can't be used. Try a function key such as F10.", Problem);
                return;
            }
            _hotkey = e.Key.ToString();
            _control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            _alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
            _shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            _captureTarget = null;
            UpdateKeyLabels();
            SetStatus($"Shortcut set to {FormatHotkey()}. Save to keep it.", Good);
            return;
        }

        if (e.Key is Key.None or Key.DeadCharProcessed or Key.Tab or Key.LeftCtrl or Key.RightCtrl or
            Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift)
        {
            SetStatus("That key can't be used. Press a normal cabinet button.", Problem);
            return;
        }
        var key = e.Key.ToString();
        if (_cabinet.Any(pair => pair.Key != _captureTarget && string.Equals(pair.Value, key, StringComparison.OrdinalIgnoreCase)))
        {
            SetStatus($"{key} is already used for another button. Press a different one.", Problem);
            return;
        }
        _cabinet[_captureTarget] = key;
        _captureTarget = null;
        UpdateKeyLabels();
        SetStatus($"Button set to {key}. Save to keep it.", Good);
    }

    private void UpdateKeyLabels()
    {
        HotkeyDisplay.Text = FormatHotkey().ToUpperInvariant();
        AssignHotkeyButton.Content = _captureTarget == "hotkey" ? "PRESS A KEY…" : "CHANGE SHORTCUT";
        Label(PreviousButton, nameof(BridgeSettings.CabinetPreviousKey));
        Label(NextButton, nameof(BridgeSettings.CabinetNextKey));
        Label(ConfirmButton, nameof(BridgeSettings.CabinetConfirmKey));
        Label(BackButton, nameof(BridgeSettings.CabinetBackKey));
        Label(RetakeButton, nameof(BridgeSettings.CabinetRetakeKey));
        Label(RefreshButton, nameof(BridgeSettings.CabinetRefreshKey));
    }

    private void Label(Button button, string property)
        => button.Content = _captureTarget == property ? "PRESS A BUTTON…" : _cabinet[property].ToUpperInvariant();

    private string FormatHotkey()
    {
        var parts = new List<string>();
        if (_control) parts.Add("Ctrl");
        if (_alt) parts.Add("Alt");
        if (_shift) parts.Add("Shift");
        parts.Add(_hotkey);
        return string.Join(" + ", parts);
    }

    // ---- Save ----

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        CancelCapture();
        _settings.RunAtWindowsStartup = RunAtStartupCheck.IsChecked == true;
        _settings.StartMinimizedToTray = StartMinimizedCheck.IsChecked == true;
        _settings.StartupPreferenceConfigured = true;
        _settings.ShowSubmissionNotifications = NotificationsCheck.IsChecked == true;
        var alertsBefore = _settings.ChallengeAlertsEnabled;
        _settings.ChallengeAlertsEnabled = ChallengeAlertsCheck.IsChecked == true;
        _settings.AutoDetectGame = AutoDetectGameCheck.IsChecked == true;
        _settings.PopupTakesFocus = PopupTakesFocusCheck.IsChecked == true;
        _settings.Hotkey = _hotkey;
        (_settings.Control, _settings.Alt, _settings.Shift) = (_control, _alt, _shift);
        _settings.CabinetPreviousKey = _cabinet[nameof(BridgeSettings.CabinetPreviousKey)];
        _settings.CabinetNextKey = _cabinet[nameof(BridgeSettings.CabinetNextKey)];
        _settings.CabinetConfirmKey = _cabinet[nameof(BridgeSettings.CabinetConfirmKey)];
        _settings.CabinetBackKey = _cabinet[nameof(BridgeSettings.CabinetBackKey)];
        _settings.CabinetRetakeKey = _cabinet[nameof(BridgeSettings.CabinetRetakeKey)];
        _settings.CabinetRefreshKey = _cabinet[nameof(BridgeSettings.CabinetRefreshKey)];
        _settings.FirstRunCompleted = true;
        try
        {
            _settings.Save();
            SetStatus("Settings saved.", Good);
            Saved?.Invoke(this, EventArgs.Empty);
            if (alertsBefore != _settings.ChallengeAlertsEnabled)
                _ = SaveAlertsToWebsiteAsync(_settings.ChallengeAlertsEnabled);
        }
        catch (Exception ex)
        {
            SetStatus($"Could not save settings: {ex.Message}", Problem);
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
            SetStatus(result.ChallengeAlerts
                ? "Settings saved. New-challenge alerts are on."
                : "Settings saved. New-challenge alerts are off.", Good);
        }
        catch (Exception ex)
        {
            BridgeLog.Warn($"Could not save the new-challenge alert switch to Arcade League: {ex.Message}");
            SetStatus($"Settings saved on this PC, but Arcade League didn't take the alert change: {ex.Message}", Problem);
        }
    }

    private void SetStatus(string text, IBrush colour)
    {
        SaveStatus.Text = text;
        SaveStatus.Foreground = colour;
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
            SetStatus($"Could not open the screenshot folder: {ex.Message}", Problem);
        }
    }

    private void Back_Click(object? sender, RoutedEventArgs e) => BackRequested?.Invoke(this, EventArgs.Empty);
}
