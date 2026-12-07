using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using ArcadeLeagueBridge.Views;

namespace ArcadeLeagueBridge;

public partial class MainWindow : Window
{
    private readonly BridgeSettings _settings;
    private readonly RainbowFrameAnimator _rainbow;
    private DashboardView? _dashboardView;
    private SubmissionWindow? _submissionWindow;
    private bool _allowClose;

    // Public parameterless constructor keeps this XAML class available to Avalonia's runtime loader.
    public MainWindow() : this(BridgeSettings.Load()) { }

    public MainWindow(BridgeSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        _rainbow = new RainbowFrameAnimator(NeonFrame);
        ShowDashboardPage();
        _ = RefreshPairStatusAsync();
        Opened += MainWindow_Opened;
        Closing += MainWindow_Closing;
    }

    private async void MainWindow_Opened(object? sender, EventArgs e)
        => await RefreshPairStatusAsync();

    public void UpdateConnectionStatus()
    {
        _dashboardView?.UpdateConnection();
    }

    private async Task RefreshPairStatusAsync()
    {
        string? token;
        try { token = _settings.GetDeviceToken(); }
        catch (Exception ex)
        {
            SetDashboardStatus($"The saved machine credential could not be read: {ex.Message}");
            return;
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            UpdateConnectionStatus();
            return;
        }

        using var api = new BridgeApiClient();
        try
        {
            var result = await api.GetPairingStatusAsync(token);
            if (result.Status == "paired")
            {
                _settings.DeviceId = result.DeviceId ?? _settings.DeviceId;
                _settings.DeviceName = result.DeviceName ?? _settings.DeviceName ?? Environment.MachineName;
                if (!string.IsNullOrWhiteSpace(result.PlayerUsername))
                    _settings.PlayerDisplayName = result.PlayerUsername;
                _settings.Save();
            }
            else if (result.Status is "revoked" or "invalid")
            {
                _settings.ClearDevice();
                _settings.Save();
                UpdateConnectionStatus();
                SetDashboardStatus("This machine connection has been revoked. Connect to Arcade League again to pair this PC.");
                return;
            }
            UpdateConnectionStatus();
        }
        catch (Exception ex)
        {
            // Keep the last known paired state and username when temporarily offline.
            UpdateConnectionStatus();
            SetDashboardStatus($"Could not refresh the Arcade League account details: {ex.Message}");
        }
    }

    public void SetGlobalHotkeyStatus(string message)
    {
        // Kept deliberately non-modal; the dashboard shows the actual Windows registration result.
        if (_dashboardView is not null) _dashboardView.SetShortcutStatus(message);
    }

    public void SetDashboardStatus(string message)
    {
        if (_dashboardView is not null) _dashboardView.SetStatus(message);
    }

    public void ShowDashboardPage()
    {
        _dashboardView = new DashboardView(_settings);
        _dashboardView.SubmitRequested += (_, _) => OpenSubmission();
        _dashboardView.ConnectRequested += (_, _) => OpenPairing();
        _dashboardView.SettingsRequested += (_, _) => NavigateToSettings();
        _dashboardView.ControlsRequested += (_, _) => NavigateToControls();
        PageHost.Content = _dashboardView;
    }

    public void NavigateToSettings()
    {
        EnsureMainWindowVisible();
        var view = new SettingsView(_settings);
        view.BackRequested += (_, _) => ShowDashboardPage();
        view.Saved += (_, _) =>
        {
            (App.Current as App)?.SettingsChanged();
            UpdateConnectionStatus();
        };
        PageHost.Content = view;
        view.Focus();
    }

    public void NavigateToControls()
    {
        EnsureMainWindowVisible();
        var view = new ControlsView(_settings);
        view.BackRequested += (_, _) => ShowDashboardPage();
        view.Saved += (_, _) => UpdateConnectionStatus();
        PageHost.Content = view;
        view.Focus();
    }

    public async void OpenPairing()
    {
        EnsureMainWindowVisible();
        var dialog = new PairingWindow(_settings);
        await dialog.ShowDialog<bool>(this);
        if (dialog.DeviceUpdated)
        {
            try
            {
                _settings.Save();
                UpdateConnectionStatus();
                await RefreshPairStatusAsync();
            }
            catch (Exception ex)
            {
                SetDashboardStatus($"Machine connection updated, but local settings could not be saved: {ex.Message}");
            }
        }
    }

    private bool _capturing;

    public async void OpenSubmission()
    {
        // A popup that exists but is hidden is mid-Retake: ignore the shortcut rather
        // than opening a second popup on top of it.
        if (_submissionWindow is not null)
        {
            if (_submissionWindow.IsVisible)
            {
                _submissionWindow.Topmost = true;
                _submissionWindow.Activate();
            }
            return;
        }
        if (_capturing) return;
        _capturing = true;

        ScreenshotResult capture;
        try
        {
            // The pixels are grabbed before the first await, so the evidence is the game
            // screen, not Bridge UI. Encoding and saving then run off the UI thread.
            capture = await ScreenshotCapture.CaptureActiveMonitorAsync(_settings.AutoDetectGame, _settings.RetroArchNetworkPort);
        }
        catch (Exception ex)
        {
            SetDashboardStatus($"Screenshot capture failed: {ex.Message}");
            return;
        }
        finally
        {
            _capturing = false;
        }

        _submissionWindow = new SubmissionWindow(capture.Path, _settings, capture.Warning, capture.DetectedGame);
        var localWindow = _submissionWindow;
        localWindow.Closed += (_, _) =>
        {
            // Captures are permanent local copies in Pictures\Arcade League Bridge\Screenshots.
            if (ReferenceEquals(_submissionWindow, localWindow)) _submissionWindow = null;
            // Put a fullscreen game back in front so the player can carry on without Alt+Tab.
            ScreenshotCapture.TryRestoreGameWindow(capture.GameWindow);
            // Closing the popup never closes the global shortcut listener. The next F10 press
            // creates a fresh screenshot and opens a fresh submission window.
        };

        // Do not use ShowDialog(owner): the main window is commonly hidden while a game runs,
        // and a modal window owned by a hidden window can fail to surface on the desktop.
        localWindow.Show();
        localWindow.Topmost = true;
        localWindow.Activate();
    }

    public void EnsureVisibleFromTray()
    {
        ShowInTaskbar = true;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void EnsureMainWindowVisible() => EnsureVisibleFromTray();

    public void ShowAbout()
    {
        var content = new StackPanel { Margin = new Avalonia.Thickness(28), Spacing = 12 };
        content.Children.Add(new TextBlock
        {
            Text = "ARCADE LEAGUE BRIDGE",
            FontSize = 23,
            FontWeight = FontWeight.Bold,
            Foreground = Brush.Parse("#19DDF4")
        });
        content.Children.Add(new TextBlock
        {
            Text = $"v{AppVersion}",
            FontSize = 14,
            Foreground = Brush.Parse("#F05CDA")
        });
        content.Children.Add(new TextBlock
        {
            Text = "The arcade PC companion for capturing gameplay screenshots and submitting Arcade League Challenge results.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Foreground = Brush.Parse("#D0DDF0")
        });
        var close = new Button
        {
            Content = "CLOSE",
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            Padding = new Avalonia.Thickness(22, 9),
            Background = Brush.Parse("#102C47"),
            Foreground = Brush.Parse("#FFFFFF")
        };
        content.Children.Add(close);
        var about = new Window
        {
            Title = "About Arcade League Bridge",
            Width = 480,
            Height = 270,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            WindowDecorations = WindowDecorations.None,
            Background = Brush.Parse("#08152D"),
            Topmost = true,
            Content = content
        };
        close.Click += (_, _) => about.Close();
        about.Show();
        about.Activate();
    }

    private static string AppVersion =>
        typeof(MainWindow).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
            .FirstOrDefault()?.InformationalVersion?.Split('+')[0] ?? "0.6.0";

    private void MainWindow_Closing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowClose) return;
        e.Cancel = true;
        Hide();
        ShowInTaskbar = false;
    }

    public void CloseForApplicationExit()
    {
        _allowClose = true;
        _rainbow.Dispose();
        // Tray-first mode intentionally creates this window without ever showing it.
        // Only call Close on a window that has actually been opened.
        if (IsVisible) Close();
    }

    private void TitleBar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Button) return;
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void MainWindow_KeyDown(object? sender, KeyEventArgs e)
    {
        var keyMatches = string.Equals(e.Key.ToString(), _settings.Hotkey, StringComparison.OrdinalIgnoreCase);
        var modifiers = e.KeyModifiers;
        var modifiersMatch =
            modifiers.HasFlag(KeyModifiers.Control) == _settings.Control &&
            modifiers.HasFlag(KeyModifiers.Alt) == _settings.Alt &&
            modifiers.HasFlag(KeyModifiers.Shift) == _settings.Shift;
        if (keyMatches && modifiersMatch)
        {
            OpenSubmission();
            e.Handled = true;
        }
    }

    private void Minimize_Click(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object? sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        Hide();
        ShowInTaskbar = false;
    }
}
