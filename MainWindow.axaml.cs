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
        TitleVersionText.Text = $"v{AppVersion}";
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
                (Avalonia.Application.Current as App)?.CheckChallengesSoon();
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
                BridgeLog.Info("Popup already open; bringing it to the front.");
                var openHandle = _submissionWindow.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
                if (_settings.PopupTakesFocus)
                {
                    _submissionWindow.Topmost = true;
                    _submissionWindow.Activate();
                    ScreenshotCapture.BringToFront(openHandle);
                }
                else
                {
                    ScreenshotCapture.ShowOnTopWithoutActivating(openHandle);
                }
            }
            else
            {
                BridgeLog.Info("Shortcut ignored: a Retake is in progress.");
            }
            return;
        }
        if (_capturing)
        {
            BridgeLog.Info("Shortcut ignored: a capture is already in progress.");
            return;
        }
        _capturing = true;

        ScreenshotResult capture;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            BridgeLog.Info($"Capturing. Window in front: {ScreenshotCapture.DescribeForegroundWindow()}");
            // The popup only appears after the capture, so the evidence is the game screen,
            // not Bridge UI. A stuck graphics driver must not block every later F10 press.
            capture = await ScreenshotCapture
                .CaptureActiveMonitorAsync(_settings.AutoDetectGame, _settings.RetroArchNetworkPort)
                .WaitAsync(TimeSpan.FromSeconds(20));
            BridgeLog.Info($"Captured {capture.Width}x{capture.Height} with {(capture.UsedGpuCapture ? "GPU" : "GDI")} capture in {timer.ElapsedMilliseconds} ms" +
                           $"{(capture.LooksBlank ? " (looks black)" : "")}; saved {Path.GetFileName(capture.Path)}.");
            var game = capture.DetectedGame;
            BridgeLog.Info(game is null
                ? "Game detection: no supported emulator recognised."
                : $"Game detection: {game.EmulatorLabel}, ROM '{game.RomName ?? "-"}', title '{game.GameTitle ?? "-"}' (from {game.Source}).");
        }
        catch (Exception ex)
        {
            BridgeLog.Error("Screenshot capture failed", ex);
            ReportShortcutFailure($"Screenshot capture failed: {(ex is TimeoutException ? "the graphics driver did not respond" : ex.Message)}");
            return;
        }
        finally
        {
            _capturing = false;
        }

        try
        {
            _submissionWindow = new SubmissionWindow(capture.Path, _settings, capture.Warning, capture.DetectedGame);
            var localWindow = _submissionWindow;
            localWindow.GameWindow = capture.GameWindow;
            localWindow.ShowActivated = _settings.PopupTakesFocus;
            localWindow.Closing += (_, _) =>
            {
                // Normally the game never lost focus, so there is nothing to do. When the popup
                // did take focus, give it back while the popup still has it: once the popup is
                // gone, Windows activates the next window itself (often the LaunchBox window).
                localWindow.Topmost = false;
                if (ScreenshotCapture.GameIsBack(capture.GameWindow)) return;
                var returned = ScreenshotCapture.ReturnToGame(capture.GameWindow);
                BridgeLog.Info(returned
                    ? "Focus returned to the game."
                    : $"Could not return focus to the game; in front: {ScreenshotCapture.DescribeForegroundWindow()}");
            };
            localWindow.Closed += (_, _) =>
            {
                // Captures are permanent local copies in Pictures\Arcade League Bridge\Screenshots.
                if (ReferenceEquals(_submissionWindow, localWindow)) _submissionWindow = null;
                BridgeLog.Info("Popup closed.");
                // Fullscreen games can take a moment to come back, and Windows may activate another
                // window (such as LaunchBox) as the popup closes. Check a few times and switch back
                // to the game until it is in front and drawing again.
                EnsureGameIsBack(capture.GameWindow);
                // Closing the popup never closes the global shortcut listener. The next F10 press
                // creates a fresh screenshot and opens a fresh submission window.
            };

            // Cover the whole screen the game is on. The captured screenshot is the backdrop, so
            // nothing behind a minimised exclusive-fullscreen game (such as LaunchBox) shows.
            // Sized by hand rather than with WindowState.FullScreen, which can activate the window
            // and so make MAME minimise itself.
            var scaling = Screens.ScreenFromPoint(new Avalonia.PixelPoint(capture.MonitorX + 1, capture.MonitorY + 1))?.Scaling ?? 1.0;
            if (scaling <= 0) scaling = 1.0;
            localWindow.WindowStartupLocation = WindowStartupLocation.Manual;
            localWindow.MinWidth = 0;
            localWindow.MinHeight = 0;
            localWindow.Position = new Avalonia.PixelPoint(capture.MonitorX, capture.MonitorY);
            localWindow.Width = capture.Width / scaling;
            localWindow.Height = capture.Height / scaling;

            // Do not use ShowDialog(owner): the main window is commonly hidden while a game runs,
            // and a modal window owned by a hidden window can fail to surface on the desktop.
            localWindow.Show();
            var handle = localWindow.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (_settings.PopupTakesFocus)
            {
                localWindow.Topmost = true;
                // Exclusive-fullscreen games need the popup to take focus to be seen at all.
                localWindow.Activate();
                var inFront = ScreenshotCapture.BringToFront(handle);
                BridgeLog.Info(inFront
                    ? "Popup shown and activated."
                    : $"Popup shown, but Windows kept another window in front: {ScreenshotCapture.DescribeForegroundWindow()}");
            }
            else
            {
                // Default: on top without taking focus. The game stays active and running, so
                // MAME does not minimise itself and nothing behind it (LaunchBox) shows.
                ScreenshotCapture.ShowOnTopWithoutActivating(handle);
                BridgeLog.Info($"Popup shown on top without taking focus; active window: {ScreenshotCapture.DescribeForegroundWindow()}");
            }
        }
        catch (Exception ex)
        {
            BridgeLog.Error("Could not open the submission popup", ex);
            _submissionWindow = null;
            ReportShortcutFailure($"The submission popup could not open: {ex.Message}");
        }
    }

    private static void EnsureGameIsBack(IntPtr gameWindow)
    {
        if (gameWindow == IntPtr.Zero) return;
        var delays = new[] { 150, 400, 900, 1800 };
        var attempt = 0;
        var timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(delays[0]) };
        timer.Tick += (_, _) =>
        {
            if (ScreenshotCapture.GameIsBack(gameWindow))
            {
                timer.Stop();
                BridgeLog.Info($"Game is back in front (check {attempt + 1}).");
                return;
            }
            ScreenshotCapture.ReturnToGame(gameWindow);
            attempt++;
            if (attempt >= delays.Length)
            {
                timer.Stop();
                BridgeLog.Warn(ScreenshotCapture.GameIsBack(gameWindow)
                    ? "Game is back in front after retries."
                    : $"Game did not come back to the front; in front: {ScreenshotCapture.DescribeForegroundWindow()}");
                return;
            }
            timer.Interval = TimeSpan.FromMilliseconds(delays[attempt]);
        };
        timer.Start();
    }

    /// <summary>When the shortcut fails, say so on screen instead of failing silently.</summary>
    private void ReportShortcutFailure(string message)
    {
        SetDashboardStatus($"{message}  (Details are in the diagnostic log: tray menu › Open Diagnostic Log.)");
        try
        {
            EnsureVisibleFromTray();
            WindowState = WindowState.Normal;
            Activate();
            ScreenshotCapture.BringToFront(TryGetPlatformHandle()?.Handle ?? IntPtr.Zero);
        }
        catch { /* Best effort. */ }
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
            Text = "ARCADE LEAGUE DESKTOP COMPANION",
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
            Title = "About Arcade League Desktop Companion",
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
