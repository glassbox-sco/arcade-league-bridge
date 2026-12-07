using Avalonia.Controls;

namespace ArcadeLeagueBridge.Views;

public partial class DashboardView : UserControl
{
    private readonly BridgeSettings _settings;

    public event EventHandler? SubmitRequested;
    public event EventHandler? ConnectRequested;
    public event EventHandler? SettingsRequested;
    public event EventHandler? ControlsRequested;

    // Public parameterless constructor keeps this XAML class available to Avalonia's runtime loader.
    public DashboardView() : this(BridgeSettings.Load()) { }

    public DashboardView(BridgeSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        UpdateConnection();
        UpdateShortcut();
    }

    public void UpdateConnection()
    {
        var connected = !string.IsNullOrWhiteSpace(_settings.GetDeviceToken()) &&
                        !string.IsNullOrWhiteSpace(_settings.DeviceId);
        ConnectionStatus.Text = connected
            ? $"CONNECTED · {_settings.DeviceName ?? Environment.MachineName}"
            : "NOT CONNECTED";
        ConnectionStatus.Foreground = Avalonia.Media.Brush.Parse(connected ? "#35F078" : "#FFB45C");
        ConnectionSubtext.Text = connected
            ? "This PC is paired with an Arcade League player account."
            : "Connect this PC to an Arcade League player account to load live Challenges.";
        PlayerDisplayNameText.Text = connected
            ? $"ARCADE LEAGUE USER · {_settings.PlayerDisplayName ?? "ACCOUNT CONNECTED"}"
            : "ARCADE LEAGUE USER · NOT PAIRED";
    }

    public void SetStatus(string message)
    {
        ConnectionSubtext.Text = message;
        ConnectionSubtext.Foreground = Avalonia.Media.Brush.Parse("#FFCE70");
    }

    public void SetShortcutStatus(string message)
    {
        ShortcutStatus.Text = message;
        ShortcutStatus.Foreground = Avalonia.Media.Brush.Parse(
            message.StartsWith("Global shortcut active:", StringComparison.OrdinalIgnoreCase)
                ? "#91F1B2"
                : "#FFCE70");
    }

    public void UpdateShortcut()
    {
        var parts = new List<string>();
        if (_settings.Control) parts.Add("Ctrl");
        if (_settings.Alt) parts.Add("Alt");
        if (_settings.Shift) parts.Add("Shift");
        parts.Add(_settings.Hotkey);
        ShortcutStatus.Text = $"Global shortcut: {string.Join(" + ", parts)}";
    }

    private void Submit_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => SubmitRequested?.Invoke(this, EventArgs.Empty);
    private void Connect_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => ConnectRequested?.Invoke(this, EventArgs.Empty);
    private void Settings_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => SettingsRequested?.Invoke(this, EventArgs.Empty);
    private void Controls_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => ControlsRequested?.Invoke(this, EventArgs.Empty);
}
