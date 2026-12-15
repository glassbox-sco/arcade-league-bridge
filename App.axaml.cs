using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace ArcadeLeagueBridge;

public partial class App : Application
{
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private WindowsGlobalHotkeyService? _hotkeyService;
    private BridgeSettings _settings = new();
    private MainWindow? _mainWindow;
    private ChallengeAlertService? _challengeAlerts;
    private ChallengeAlertWindow? _alertWindow;
    private bool _exiting;

    public ICommand ShowMainCommand { get; }
    public ICommand SubmitCommand { get; }
    public ICommand PairCommand { get; }
    public ICommand SettingsCommand { get; }
    public ICommand ExitCommand { get; }
    public ICommand OpenLogCommand { get; }

    public App()
    {
        ShowMainCommand = new RelayCommand(ShowMain);
        SubmitCommand = new RelayCommand(() => _mainWindow?.OpenSubmission());
        PairCommand = new RelayCommand(() =>
        {
            ShowMain();
            _mainWindow?.OpenPairing();
        });
        SettingsCommand = new RelayCommand(() =>
        {
            ShowMain();
            _mainWindow?.NavigateToSettings();
        });
        ExitCommand = new RelayCommand(ExitApplication);
        OpenLogCommand = new RelayCommand(BridgeLog.OpenFolder);
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        DataContext = this;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _desktop = desktop;
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _settings = BridgeSettings.Load();

            var installerOptionsApplied = InstallerOptions.TryApply(_settings);
            if (installerOptionsApplied)
                _settings.StartupPreferenceConfigured = true;
            else if (!_settings.StartupPreferenceConfigured)
            {
                // Migrate existing Preview 6 installs from the old visible-first default to tray-first.
                _settings.StartMinimizedToTray = true;
                _settings.StartupPreferenceConfigured = true;
            }
            _settings.FirstRunCompleted = true;
            try
            {
                _settings.Save();
                if (OperatingSystem.IsWindows()) WindowsStartupRegistration.Apply(_settings.RunAtWindowsStartup);
            }
            catch { /* Settings pages surface any later save errors to the user. */ }

            _mainWindow = new MainWindow(_settings);

            // Avalonia's classic desktop lifetime automatically calls Show() on MainWindow
            // during startup. Leave MainWindow unassigned for tray-first mode so the dashboard
            // is never created as a visible window or briefly flashed before being hidden.
            // ShowMain() assigns it when the player explicitly opens the setup dashboard.
            if (!_settings.StartMinimizedToTray)
            {
                _mainWindow.ShowInTaskbar = true;
                desktop.MainWindow = _mainWindow;
            }

            // Keep a tray app alive after an unexpected UI error, but record it.
            Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (_, e) =>
            {
                BridgeLog.Error("Unhandled UI exception", e.Exception);
                e.Handled = true;
            };
            RefreshGlobalHotkey();
            StartShowExistingListener();
            _challengeAlerts = new ChallengeAlertService(_settings, ShowChallengeAlert);
            _challengeAlerts.Start();
            desktop.Exit += (_, _) => DisposeServices();
        }

        base.OnFrameworkInitializationCompleted();
    }

    public void RefreshGlobalHotkey()
    {
        _hotkeyService?.Dispose();
        _hotkeyService = new WindowsGlobalHotkeyService();
        var result = _hotkeyService.Register(_settings, () =>
        {
            BridgeLog.Info($"Shortcut {FormatHotkey(_settings)} pressed.");
            _mainWindow?.OpenSubmission();
        });
        if (!result.Success)
        {
            BridgeLog.Warn($"Shortcut {FormatHotkey(_settings)} could not be registered: {result.Message}");
            _mainWindow?.SetGlobalHotkeyStatus(result.Message);
        }
        else
        {
            BridgeLog.Info($"Shortcut {FormatHotkey(_settings)} registered.");
            _mainWindow?.SetGlobalHotkeyStatus($"Global shortcut active: {FormatHotkey(_settings)}");
        }
    }

    public void ShowMain()
    {
        if (_mainWindow is null || _exiting) return;
        if (_desktop is not null && !ReferenceEquals(_desktop.MainWindow, _mainWindow))
            _desktop.MainWindow = _mainWindow;
        _mainWindow.EnsureVisibleFromTray();
        _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    public void SettingsChanged()
    {
        try
        {
            _settings.Save();
            if (OperatingSystem.IsWindows()) WindowsStartupRegistration.Apply(_settings.RunAtWindowsStartup);
            RefreshGlobalHotkey();
            _mainWindow?.UpdateConnectionStatus();
        }
        catch (Exception ex)
        {
            _mainWindow?.SetDashboardStatus($"Settings could not be saved: {ex.Message}");
        }
    }

    public BridgeSettings Settings => _settings;

    /// <summary>Checks the live challenges straight away (for example after pairing).</summary>
    public void CheckChallengesSoon() => _ = _challengeAlerts?.CheckNowAsync();

    private void ShowChallengeAlert(IReadOnlyList<BridgeChallenge> challenges)
    {
        if (_exiting || challenges.Count == 0) return;
        try
        {
            _alertWindow?.Close();
            var window = new ChallengeAlertWindow(challenges);
            window.Closed += (_, _) => { if (ReferenceEquals(_alertWindow, window)) _alertWindow = null; };
            _alertWindow = window;
            window.ShowInCorner();
        }
        catch (Exception ex)
        {
            BridgeLog.Error("Could not show the new-challenge alert", ex);
        }
    }

    public void ExitApplication()
    {
        if (_exiting) return;
        _exiting = true;
        if (_mainWindow is not null) _mainWindow.CloseForApplicationExit();
        DisposeServices();
        _desktop?.Shutdown();
    }

    private static string FormatHotkey(BridgeSettings settings)
    {
        var parts = new List<string>();
        if (settings.Control) parts.Add("Ctrl");
        if (settings.Alt) parts.Add("Alt");
        if (settings.Shift) parts.Add("Shift");
        parts.Add(settings.Hotkey);
        return string.Join(" + ", parts);
    }

    private EventWaitHandle? _showExistingEvent;

    /// <summary>Lets a second launch of Bridge bring this running copy's window forward.</summary>
    private void StartShowExistingListener()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            _showExistingEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowExistingEventName);
        }
        catch { return; }

        var showEvent = _showExistingEvent;
        var listener = new Thread(() =>
        {
            try
            {
                while (!_exiting && showEvent.WaitOne())
                {
                    if (_exiting) break;
                    Avalonia.Threading.Dispatcher.UIThread.Post(ShowMain);
                }
            }
            catch (ObjectDisposedException) { /* Shutting down. */ }
        })
        { IsBackground = true, Name = "Arcade League Bridge instance listener" };
        listener.Start();
    }

    private void DisposeServices()
    {
        _hotkeyService?.Dispose();
        _hotkeyService = null;
        _challengeAlerts?.Dispose();
        _challengeAlerts = null;
        _exiting = true;
        var showEvent = _showExistingEvent;
        _showExistingEvent = null;
        if (showEvent is not null)
        {
            try { showEvent.Set(); } catch { }
            showEvent.Dispose();
        }
    }
}
