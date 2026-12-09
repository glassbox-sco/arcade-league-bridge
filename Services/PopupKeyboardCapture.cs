using System.Runtime.InteropServices;
using System.Text;

namespace ArcadeLeagueBridge;

/// <summary>
/// While the submission popup is on screen, takes the keyboard exclusively so that
/// nothing else sees the keys: not the emulator (MAME reads the keyboard with raw input even
/// when it is in the background, so ESC would quit the game and typed digits would insert
/// coins or press Start), and not frontend "exit emulator" hotkeys (LaunchBox/BigBox
/// AutoHotkey scripts bound to ESC).
///
/// A low-level keyboard hook installed when the popup opens runs before hooks installed
/// earlier and before raw input is generated. It swallows each key and hands it to Bridge
/// instead. Alt and Windows-key combinations (Alt+Tab, Alt+F4, Win) always pass through,
/// and nothing is intercepted while another window is active.
/// </summary>
internal sealed class PopupKeyboardCapture : IDisposable
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmSysKeyDown = 0x0104;
    private const uint WmQuit = 0x0012;
    private const uint LlkhfAltDown = 0x20;

    private readonly IntPtr _popup;
    private readonly IntPtr _game;
    private readonly Action<uint, string?> _onKeyDown;
    private readonly ManualResetEventSlim _started = new(false);
    private readonly Thread _thread;
    private LowLevelKeyboardProc? _procedure;   // kept alive for as long as the hook exists
    private IntPtr _hook;
    private uint _threadId;
    private bool _shift;
    private bool _ctrl;
    private int _disposed;

    private PopupKeyboardCapture(IntPtr popup, IntPtr game, Action<uint, string?> onKeyDown)
    {
        _popup = popup;
        _game = game;
        _onKeyDown = onKeyDown;
        _thread = new Thread(Run) { IsBackground = true, Name = "Arcade League Bridge popup keyboard" };
    }

    public bool IsActive => _hook != IntPtr.Zero;

    /// <summary>Starts capturing for the given popup window, or returns null if it cannot.</summary>
    /// <param name="game">The game window. The popup normally stays inactive so the game keeps
    /// running (MAME minimises itself when another app is activated), so keys are captured while
    /// either the popup or the game is the active window.</param>
    public static PopupKeyboardCapture? TryStart(IntPtr popup, IntPtr game, Action<uint, string?> onKeyDown)
    {
        if (!OperatingSystem.IsWindows() || popup == IntPtr.Zero) return null;
        var capture = new PopupKeyboardCapture(popup, game, onKeyDown);
        capture._thread.Start();
        capture._started.Wait(TimeSpan.FromSeconds(2));
        if (capture.IsActive) return capture;
        capture.Dispose();
        return null;
    }

    private void Run()
    {
        _threadId = GetCurrentThreadId();
        _procedure = HookCallback;
        _hook = SetWindowsHookEx(WhKeyboardLl, _procedure, GetModuleHandle(null), 0);
        _started.Set();
        if (_hook == IntPtr.Zero) return;
        try
        {
            // A low-level hook is called through the installing thread's message loop,
            // so this thread only pumps messages until it is told to stop.
            while (GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref message);
                DispatchMessage(ref message);
            }
        }
        finally
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }

    private IntPtr HookCallback(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0) return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        try
        {
            var data = Marshal.PtrToStructure<KeyboardHookData>(lParam);
            var message = (int)wParam;
            var down = message is WmKeyDown or WmSysKeyDown;
            var vk = data.VirtualKey;

            if (vk is 0x10 or 0xA0 or 0xA1) _shift = down;
            if (vk is 0x11 or 0xA2 or 0xA3) _ctrl = down;

            // Only while the popup is on screen and the popup or the game is the active window,
            // so switching to another app (Alt+Tab) gives that app its keyboard back.
            var foreground = GetForegroundWindow();
            var capturing = IsWindowVisible(_popup) &&
                            (foreground == _popup || (_game != IntPtr.Zero && foreground == _game));
            if (!capturing) return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
            // Alt, Windows keys and Alt combinations (Alt+Tab, Alt+F4) always behave normally.
            if (vk is 0x12 or 0xA4 or 0xA5 or 0x5B or 0x5C || (data.Flags & LlkhfAltDown) != 0)
                return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);

            if (down)
            {
                var text = _ctrl ? null : KeyText(vk, data.ScanCode);
                _onKeyDown(vk, text);
            }
            return new IntPtr(1);   // swallowed: no other app, hook or raw-input reader sees it
        }
        catch
        {
            return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        }
    }

    /// <summary>The character a key produces with the current Shift / Caps Lock state.</summary>
    private string? KeyText(uint vk, uint scanCode)
    {
        var state = new byte[256];
        if (_shift) state[0x10] = 0x80;
        if ((GetKeyState(0x14) & 1) != 0) state[0x14] = 0x01;
        var buffer = new StringBuilder(8);
        var layout = GetKeyboardLayout(GetWindowThreadProcessId(_popup, out _));
        // Flag 0x4: do not change the keyboard's dead-key state (Windows 10 1607+).
        var count = ToUnicodeEx(vk, scanCode, state, buffer, buffer.Capacity, 0x4, layout);
        return count > 0 ? buffer.ToString(0, count) : null;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        if (_threadId != 0) PostThreadMessage(_threadId, WmQuit, UIntPtr.Zero, IntPtr.Zero);
        _started.Dispose();
    }

    private delegate IntPtr LowLevelKeyboardProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardHookData
    {
        public uint VirtualKey;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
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

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int hookId, LowLevelKeyboardProc procedure, IntPtr module, uint threadId);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? moduleName);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern int GetMessage(out NativeMessage message, IntPtr window, uint filterMin, uint filterMax);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool TranslateMessage(ref NativeMessage message);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref NativeMessage message);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool PostThreadMessage(uint threadId, uint message, UIntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern short GetKeyState(int virtualKey);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint threadId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ToUnicodeEx(uint virtualKey, uint scanCode, byte[] keyState, StringBuilder buffer, int bufferSize, uint flags, IntPtr layout);
}
