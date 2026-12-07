using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ArcadeLeagueBridge.Views;

public partial class ControlsView : UserControl
{
    private readonly BridgeSettings _settings;
    private readonly Dictionary<string, string> _mappings = new(StringComparer.Ordinal)
    {
        [nameof(BridgeSettings.CabinetPreviousKey)] = "Up",
        [nameof(BridgeSettings.CabinetNextKey)] = "Down",
        [nameof(BridgeSettings.CabinetConfirmKey)] = "Enter",
        [nameof(BridgeSettings.CabinetBackKey)] = "Escape",
        [nameof(BridgeSettings.CabinetRetakeKey)] = "R",
        [nameof(BridgeSettings.CabinetRefreshKey)] = "F5"
    };

    private string? _captureTarget;
    public event EventHandler? BackRequested;
    public event EventHandler? Saved;

    // Public parameterless constructor keeps this XAML class available to Avalonia's runtime loader.
    public ControlsView() : this(BridgeSettings.Load()) { }

    public ControlsView(BridgeSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        _mappings[nameof(BridgeSettings.CabinetPreviousKey)] = settings.CabinetPreviousKey;
        _mappings[nameof(BridgeSettings.CabinetNextKey)] = settings.CabinetNextKey;
        _mappings[nameof(BridgeSettings.CabinetConfirmKey)] = settings.CabinetConfirmKey;
        _mappings[nameof(BridgeSettings.CabinetBackKey)] = settings.CabinetBackKey;
        _mappings[nameof(BridgeSettings.CabinetRetakeKey)] = settings.CabinetRetakeKey;
        _mappings[nameof(BridgeSettings.CabinetRefreshKey)] = settings.CabinetRefreshKey;
        UpdateButtons();
    }

    private void BeginCapture(string property)
    {
        _captureTarget = property;
        CaptureHint.Text = "Press the physical USB cabinet button now. Its keyboard key will be assigned.";
        CaptureHint.Foreground = Avalonia.Media.Brush.Parse("#FFCE70");
        Focusable = true;
        Focus();
    }

    private void ControlsView_KeyDown(object? sender, KeyEventArgs e)
    {
        if (_captureTarget is null) return;
        if (e.Key is Key.None or Key.DeadCharProcessed or Key.Tab or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift)
        {
            e.Handled = true;
            CaptureHint.Text = "That key cannot be assigned. Press a normal cabinet button.";
            return;
        }

        if (_mappings.Any(pair => pair.Key != _captureTarget && string.Equals(pair.Value, e.Key.ToString(), StringComparison.OrdinalIgnoreCase)))
        {
            e.Handled = true;
            CaptureHint.Text = $"{e.Key} is already assigned to another action. Choose a different cabinet button.";
            return;
        }

        _mappings[_captureTarget] = e.Key.ToString();
        _captureTarget = null;
        UpdateButtons();
        CaptureHint.Text = $"Button assigned to {e.Key}. Save Controls to keep the new mapping.";
        CaptureHint.Foreground = Avalonia.Media.Brush.Parse("#91E8A9");
        e.Handled = true;
    }

    private void UpdateButtons()
    {
        PreviousButton.Content = $"ASSIGN: {_mappings[nameof(BridgeSettings.CabinetPreviousKey)].ToUpperInvariant()}";
        NextButton.Content = $"ASSIGN: {_mappings[nameof(BridgeSettings.CabinetNextKey)].ToUpperInvariant()}";
        ConfirmButton.Content = $"ASSIGN: {_mappings[nameof(BridgeSettings.CabinetConfirmKey)].ToUpperInvariant()}";
        BackButton.Content = $"ASSIGN: {_mappings[nameof(BridgeSettings.CabinetBackKey)].ToUpperInvariant()}";
        RetakeButton.Content = $"ASSIGN: {_mappings[nameof(BridgeSettings.CabinetRetakeKey)].ToUpperInvariant()}";
        RefreshButton.Content = $"ASSIGN: {_mappings[nameof(BridgeSettings.CabinetRefreshKey)].ToUpperInvariant()}";
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        _settings.CabinetPreviousKey = _mappings[nameof(BridgeSettings.CabinetPreviousKey)];
        _settings.CabinetNextKey = _mappings[nameof(BridgeSettings.CabinetNextKey)];
        _settings.CabinetConfirmKey = _mappings[nameof(BridgeSettings.CabinetConfirmKey)];
        _settings.CabinetBackKey = _mappings[nameof(BridgeSettings.CabinetBackKey)];
        _settings.CabinetRetakeKey = _mappings[nameof(BridgeSettings.CabinetRetakeKey)];
        _settings.CabinetRefreshKey = _mappings[nameof(BridgeSettings.CabinetRefreshKey)];
        try
        {
            _settings.Save();
            SaveStatus.Text = "Cabinet controls saved.";
            SaveStatus.Foreground = Avalonia.Media.Brush.Parse("#35F078");
            Saved?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            SaveStatus.Text = $"Could not save controls: {ex.Message}";
            SaveStatus.Foreground = Avalonia.Media.Brush.Parse("#FFB45C");
        }
    }

    private void Previous_Click(object? s, RoutedEventArgs e) => BeginCapture(nameof(BridgeSettings.CabinetPreviousKey));
    private void Next_Click(object? s, RoutedEventArgs e) => BeginCapture(nameof(BridgeSettings.CabinetNextKey));
    private void Confirm_Click(object? s, RoutedEventArgs e) => BeginCapture(nameof(BridgeSettings.CabinetConfirmKey));
    private void BackKey_Click(object? s, RoutedEventArgs e) => BeginCapture(nameof(BridgeSettings.CabinetBackKey));
    private void Retake_Click(object? s, RoutedEventArgs e) => BeginCapture(nameof(BridgeSettings.CabinetRetakeKey));
    private void Refresh_Click(object? s, RoutedEventArgs e) => BeginCapture(nameof(BridgeSettings.CabinetRefreshKey));
    private void Back_Click(object? sender, RoutedEventArgs e) => BackRequested?.Invoke(this, EventArgs.Empty);
}
