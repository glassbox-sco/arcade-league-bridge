using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Avalonia.Threading;

namespace ArcadeLeagueBridge;

/// <summary>Native Windows global shortcut listener. Other desktop backends are added separately.</summary>
internal sealed class WindowsGlobalHotkeyService : IDisposable
{
    private const uint WmHotkey = 0x0312;
    private const uint WmQuit = 0x0012;
    private const int HotkeyId = 0xA16;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModNoRepeat = 0x4000;
    private static readonly IntPtr HwndMessage = new(-3);
    private static readonly ConcurrentDictionary<IntPtr, WindowsGlobalHotkeyService> Instances = new();

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr WindowProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClassEx
    {
        public uint Size;
        public uint Style;
        public WindowProc WindowProcedure;
        public int ClassExtra;
        public int WindowExtra;
        public IntPtr Instance;
        public IntPtr Icon;
        public IntPtr Cursor;
        public IntPtr Background;
        public string? MenuName;
        public string ClassName;
        public IntPtr SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMessage
    {
        public IntPtr Hwnd;
        public uint Message;
        public UIntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public NativePoint Point;
        public uint Private;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassEx(ref WindowClassEx windowClass);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool UnregisterClass(string className, IntPtr instance);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateWindowEx(uint exStyle, string className, string windowName, uint style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint virtualKey);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll", SetLastError = true)] private static extern int GetMessage(out NativeMessage message, IntPtr hwnd, uint minFilter, uint maxFilter);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref NativeMessage message);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref NativeMessage message);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool PostThreadMessage(uint threadId, uint message, UIntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr DefWindowProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? moduleName);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

    private readonly ManualResetEventSlim _ready = new(false);
    private Thread? _thread;
    private WindowProc? _windowProc;
    private readonly string _className = $"ArcadeLeagueBridge.Hotkey.{Guid.NewGuid():N}";
    private Action? _callback;
    private IntPtr _window;
    private uint _threadId;
    private IntPtr _instance;
    private string? _initializationError;
    private uint _requestedModifiers;
    private uint _requestedVirtualKey;
    private string _requestedHotkeyLabel = "the configured shortcut";
    private bool _registered;
    private bool _disposed;

    public WindowsGlobalHotkeyService() { }

    public (bool Success, string Message) Register(BridgeSettings settings, Action callback)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(WindowsGlobalHotkeyService));
        if (!OperatingSystem.IsWindows())
            return (false, "Global shortcuts are currently implemented on Windows. Linux and macOS shortcut backends will be added for those releases.");
        _callback = callback;
        _requestedVirtualKey = ToVirtualKey(settings.Hotkey);
        _requestedHotkeyLabel = FormatHotkey(settings);
        if (_requestedVirtualKey == 0)
            return (false, $"The shortcut key '{settings.Hotkey}' is not supported. Choose a function key or standard keyboard key.");
        // Windows reserves a bare F12 for the debugger, so RegisterHotKey always fails for it.
        if (_requestedVirtualKey == 0x7B && !settings.Control && !settings.Alt && !settings.Shift)
            return (false, "Windows reserves F12 on its own. Choose another key, or add Ctrl, Alt or Shift.");

        _requestedModifiers = ModNoRepeat;
        if (settings.Control) _requestedModifiers |= ModControl;
        if (settings.Alt) _requestedModifiers |= ModAlt;
        if (settings.Shift) _requestedModifiers |= ModShift;

        _windowProc = WindowProcedure;
        _thread = new Thread(MessageThread) { IsBackground = true, Name = "Arcade League Bridge hotkey listener" };
        _thread.Start();
        if (!_ready.Wait(TimeSpan.FromSeconds(4)))
        {
            Dispose();
            return (false, "Windows did not start the global shortcut listener in time.");
        }
        if (_window == IntPtr.Zero || _initializationError is not null || !_registered)
        {
            var message = _initializationError ?? "Windows could not register the global shortcut.";
            Dispose();
            return (false, message);
        }

        return (true, $"Global shortcut active: {FormatHotkey(settings)}");
    }

    private void MessageThread()
    {
        _threadId = GetCurrentThreadId();
        _instance = GetModuleHandle(null);
        var classDefinition = new WindowClassEx
        {
            Size = (uint)Marshal.SizeOf<WindowClassEx>(),
            WindowProcedure = _windowProc!,
            Instance = _instance,
            ClassName = _className
        };
        if (RegisterClassEx(ref classDefinition) == 0)
        {
            _initializationError = $"Could not register the native shortcut window (Windows error {Marshal.GetLastWin32Error()}).";
            _ready.Set();
            return;
        }

        _window = CreateWindowEx(0, _className, "ArcadeLeagueBridge.Hotkey", 0,
            0, 0, 0, 0, HwndMessage, IntPtr.Zero, _instance, IntPtr.Zero);
        if (_window == IntPtr.Zero)
        {
            _initializationError = $"Could not create the native shortcut window (Windows error {Marshal.GetLastWin32Error()}).";
            _ = UnregisterClass(_className, _instance);
            _ready.Set();
            return;
        }

        Instances[_window] = this;

        // RegisterHotKey must be called on the same thread that created the target HWND.
        // Preview 5 created this message-only window on the listener thread but attempted
        // to register it from the Avalonia UI thread, which produced ERROR_WINDOW_OF_OTHER_THREAD (1408).
        _registered = RegisterHotKey(_window, HotkeyId, _requestedModifiers, _requestedVirtualKey);
        if (!_registered)
        {
            var error = Marshal.GetLastWin32Error();
            _initializationError = error == 1409
                ? $"Could not register {_requestedHotkeyLabel}: another application already owns this shortcut (Windows error 1409). Choose another shortcut in Settings."
                : error == 1408
                    ? "Windows rejected the shortcut window because it belongs to another thread. Restart Arcade League Desktop Companion and try again."
                    : $"Could not register {_requestedHotkeyLabel} (Windows error {error}).";
            _ready.Set();
            Instances.TryRemove(_window, out _);
            _ = DestroyWindow(_window);
            _window = IntPtr.Zero;
            _ = UnregisterClass(_className, _instance);
            return;
        }

        _ready.Set();
        try
        {
            while (GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
            {
                _ = TranslateMessage(ref message);
                _ = DispatchMessage(ref message);
            }
        }
        finally
        {
            Instances.TryRemove(_window, out _);
            if (_registered) _ = UnregisterHotKey(_window, HotkeyId);
            _registered = false;
            _ = DestroyWindow(_window);
            _window = IntPtr.Zero;
            _ = UnregisterClass(_className, _instance);
        }
    }

    private static IntPtr WindowProcedure(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message == WmHotkey && Instances.TryGetValue(hwnd, out var service) && wParam.ToInt32() == HotkeyId)
        {
            var callback = service._callback;
            if (callback is not null) Dispatcher.UIThread.Post(callback);
            return IntPtr.Zero;
        }
        return DefWindowProc(hwnd, message, wParam, lParam);
    }

    private static uint ToVirtualKey(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return 0;
        var key = value.Trim();
        if (key.Length == 1)
        {
            var character = char.ToUpperInvariant(key[0]);
            if (character is >= 'A' and <= 'Z' or >= '0' and <= '9') return character;
        }
        if (key.Length >= 2 && key[0] == 'F' && int.TryParse(key[1..], out var functionKey) && functionKey is >= 1 and <= 24)
            return (uint)(0x70 + functionKey - 1);
        if (key.Length == 2 && key[0] == 'D' && key[1] is >= '0' and <= '9') return key[1];
        if (key.StartsWith("NumPad", StringComparison.OrdinalIgnoreCase) && key.Length == 7 && key[6] is >= '0' and <= '9')
            return (uint)(0x60 + key[6] - '0');
        return key.ToUpperInvariant() switch
        {
            "ENTER" or "RETURN" => 0x0D,
            "ESCAPE" or "ESC" => 0x1B,
            "SPACE" => 0x20,
            "TAB" => 0x09,
            "BACK" or "BACKSPACE" => 0x08,
            "UP" => 0x26,
            "DOWN" => 0x28,
            "LEFT" => 0x25,
            "RIGHT" => 0x27,
            "HOME" => 0x24,
            "END" => 0x23,
            "PAGEUP" => 0x21,
            "PAGEDOWN" => 0x22,
            "INSERT" => 0x2D,
            "DELETE" => 0x2E,
            "OEMCOMMA" or "COMMA" => 0xBC,
            "OEMPERIOD" or "PERIOD" => 0xBE,
            "PAUSE" => 0x13,
            "SCROLL" or "SCROLLLOCK" => 0x91,
            "APPS" => 0x5D,
            "MULTIPLY" => 0x6A,
            "ADD" => 0x6B,
            "SUBTRACT" => 0x6D,
            "DECIMAL" => 0x6E,
            "DIVIDE" => 0x6F,
            "OEMSEMICOLON" or "OEM1" => 0xBA,
            "OEMPLUS" => 0xBB,
            "OEMMINUS" => 0xBD,
            "OEMQUESTION" or "OEM2" => 0xBF,
            "OEMTILDE" or "OEM3" => 0xC0,
            "OEMOPENBRACKETS" or "OEM4" => 0xDB,
            "OEMPIPE" or "OEM5" => 0xDC,
            "OEMCLOSEBRACKETS" or "OEM6" => 0xDD,
            "OEMQUOTES" or "OEM7" => 0xDE,
            "OEMBACKSLASH" or "OEM102" => 0xE2,
            _ => 0
        };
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

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_threadId != 0) _ = PostThreadMessage(_threadId, WmQuit, UIntPtr.Zero, IntPtr.Zero);
        if (_thread is not null && _thread.IsAlive && Thread.CurrentThread != _thread) _ = _thread.Join(TimeSpan.FromSeconds(2));
        _ready.Dispose();
        _callback = null;
    }
}
