using System.Runtime.InteropServices;
using SkiaSharp;

namespace ArcadeLeagueBridge;

/// <summary>
/// Windows desktop capture backend for the first Avalonia release. The public
/// interface is platform-neutral so Linux/macOS capture backends can be added
/// without changing the submission workflow.
/// </summary>
public static class ScreenshotCapture
{
    private const int SmCxScreen = 0;
    private const int SmCyScreen = 1;
    private const uint Srccopy = 0x00CC0020;
    private const uint CaptureBlt = 0x40000000;
    private const uint DibRgbColors = 0;
    private const uint BiRgb = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public BitmapInfoHeader Header;
        public uint Colors;
    }

    private const uint MonitorDefaultToPrimary = 0x00000001;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left; public int Top; public int Right; public int Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public uint Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    private const int SwRestore = 9;
    private const int SwShow = 5;
    private static readonly IntPtr HwndTopmost = new(-1);
    private static readonly IntPtr HwndTop = IntPtr.Zero;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpShowWindow = 0x0040;
    private const uint SwpNoActivate = 0x0010;
    private const int GwlExStyle = -20;
    private const long WsExNoActivate = 0x08000000;
    private const long WsExTopmost = 0x00000008;
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern void SwitchToThisWindow(IntPtr window, [MarshalAs(UnmanagedType.Bool)] bool altTab);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool AttachThreadInput(uint attach, uint attachTo, bool doAttach);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool BringWindowToTop(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr SetFocus(IntPtr window);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, System.Text.StringBuilder text, int maxCount);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern bool BitBlt(IntPtr destDc, int x, int y, int width, int height,
        IntPtr sourceDc, int sourceX, int sourceY, uint rasterOperation);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint startScan, uint scanLines,
        IntPtr bits, ref BitmapInfo info, uint usage);

    /// <summary>Server-side upload limit for a single screenshot.</summary>
    public const long MaxUploadBytes = 15L * 1024 * 1024;

    /// <summary>
    /// Captures the monitor the game is on (the monitor holding the foreground
    /// window, falling back to the primary monitor) using GPU capture first and GDI as
    /// a fallback, then encodes and saves it, all on a background thread so the UI
    /// never freezes.
    /// </summary>
    public static async Task<ScreenshotResult> CaptureActiveMonitorAsync(bool detectGame = true, int retroArchPort = 55355)
    {
        // The popup is only shown after this completes, so the whole capture can run
        // off the UI thread without the Bridge window appearing in the evidence.
        return await Task.Run(() =>
        {
            var frame = CaptureActiveMonitorPixels();
            // Work out which game is running while the emulator is still in front.
            var detected = detectGame ? GameDetector.Detect(frame.GameWindow, retroArchPort) : null;
            return EncodeAndSave(frame) with { DetectedGame = detected };
        }).ConfigureAwait(true);
    }

    /// <summary>Synchronous variant kept for callers that cannot await.</summary>
    public static string CapturePrimaryMonitor() => EncodeAndSave(CaptureActiveMonitorPixels()).Path;

    private static CapturedFrame CaptureActiveMonitorPixels()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Desktop screenshot capture is currently implemented for Windows. Linux and macOS capture backends are planned for a later release.");

        var gameWindow = GetForegroundWindow();
        var monitor = MonitorFromWindow(gameWindow, MonitorDefaultToPrimary);
        var bounds = GetMonitorBounds(monitor);

        // 1) GPU capture (DXGI Desktop Duplication). Sees fullscreen DirectX, OpenGL and
        //    Vulkan games that GDI returns as black. One retry covers the brief
        //    "access lost" state while a game is switching display modes.
        CapturedFrame? gpuFrame = null;
        string? gpuFailure = null;
        for (var attempt = 0; attempt < 2 && gpuFrame is null; attempt++)
        {
            if (DesktopDuplicationCapture.TryCapture(monitor, out var w, out var h, out var px, out gpuFailure) && px is not null)
                gpuFrame = new CapturedFrame(w, h, px, gameWindow, CaptureMethod.Gpu, bounds.Left, bounds.Top);
            else if (attempt == 0)
                Thread.Sleep(150);
        }
        if (gpuFrame is { } gpu && !LooksBlank(gpu)) return gpu;
        BridgeLog.Info(gpuFrame is null
            ? $"GPU capture unavailable ({gpuFailure ?? "unknown reason"}); using GDI capture."
            : "GPU capture returned a black frame; trying GDI capture.");

        // 2) GDI fallback (remote desktop sessions, unusual drivers, or a GPU frame that
        //    came back black). Keep whichever result actually has picture content.
        try
        {
            var width = bounds.Right - bounds.Left;
            var height = bounds.Bottom - bounds.Top;
            if (width <= 0 || height <= 0)
                throw new InvalidOperationException("Windows did not report a valid display size.");
            var byteCountLong = checked((long)width * height * 4);
            if (byteCountLong > int.MaxValue)
                throw new InvalidOperationException("The display is too large to capture in memory.");
            var pixelBytes = new byte[(int)byteCountLong];
            CaptureBgraPixels(bounds.Left, bounds.Top, width, height, pixelBytes);
            var gdiFrame = new CapturedFrame(width, height, pixelBytes, gameWindow, CaptureMethod.Gdi, bounds.Left, bounds.Top);
            if (gpuFrame is null || !LooksBlank(gdiFrame)) return gdiFrame;
            return gpuFrame.Value;
        }
        catch when (gpuFrame is not null)
        {
            return gpuFrame.Value;
        }
        catch (Exception ex) when (gpuFailure is not null)
        {
            throw new InvalidOperationException($"{ex.Message} (GPU capture was also unavailable: {gpuFailure})", ex);
        }
    }

    private static ScreenshotResult EncodeAndSave(CapturedFrame frame)
    {
        var looksBlank = LooksBlank(frame);

        using var bitmap = new SKBitmap(new SKImageInfo(frame.Width, frame.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        var pixels = bitmap.GetPixels();
        if (pixels == IntPtr.Zero) throw new InvalidOperationException("SkiaSharp could not allocate the screenshot bitmap.");
        Marshal.Copy(frame.Pixels, 0, pixels, frame.Pixels.Length);
        Array.Clear(frame.Pixels);

        // Keep every capture as a permanent local screenshot. The same file is used
        // for preview and upload; no crop or resize is applied.
        var baseName = $"capture_{DateTime.Now:yyyyMMdd_HHmmss_fff}_{Guid.NewGuid():N}";

        // 1) Lossless WebP. In lossless mode the "quality" value is encoder effort:
        //    100 is several times slower than 70 for only a few percent smaller files.
        byte[]? encoded = null;
        var extension = ".webp";
        var lossy = false;
        try
        {
            using var pixmap = bitmap.PeekPixels();
            if (pixmap is not null)
            {
                using var webpData = SKWebpEncoder.Encode(pixmap,
                    new SKWebpEncoderOptions(SKWebpEncoderCompression.Lossless, 70f));
                if (webpData is not null && webpData.Size > 0) encoded = webpData.ToArray();
            }
        }
        catch { encoded = null; }

        // 2) Lossless PNG if WebP failed.
        if (encoded is null)
        {
            using var pngData = bitmap.Encode(SKEncodedImageFormat.Png, 100)
                ?? throw new InvalidDataException("The lossless PNG screenshot encoder failed.");
            encoded = pngData.ToArray();
            extension = ".png";
        }

        // 3) Busy 4K screens can exceed the upload limit losslessly. Fall back to a
        //    near-visually-lossless image so the submission is not rejected.
        if (encoded.LongLength > MaxUploadBytes)
        {
            foreach (var quality in new[] { 95, 90, 82 })
            {
                using var jpegData = bitmap.Encode(SKEncodedImageFormat.Jpeg, quality);
                if (jpegData is null) continue;
                var candidate = jpegData.ToArray();
                if (candidate.LongLength <= MaxUploadBytes)
                {
                    encoded = candidate;
                    extension = ".jpg";
                    lossy = true;
                    break;
                }
            }
        }

        var path = SaveScreenshotBytes(encoded, extension, baseName);
        return new ScreenshotResult(path, frame.Width, frame.Height, looksBlank, lossy)
        {
            GameWindow = frame.GameWindow,
            MonitorX = frame.MonitorX,
            MonitorY = frame.MonitorY,
            UsedGpuCapture = frame.Method == CaptureMethod.Gpu
        };
    }

    /// <summary>
    /// Exclusive-fullscreen DirectX/OpenGL games are not visible to GDI capture and
    /// come back as a solid black frame. Sample a grid of pixels to detect that.
    /// </summary>
    private static bool LooksBlank(CapturedFrame frame)
    {
        const int samplesPerAxis = 48;
        var maxChannel = 0;
        for (var sy = 0; sy < samplesPerAxis; sy++)
        {
            var y = (int)((long)(frame.Height - 1) * sy / (samplesPerAxis - 1));
            for (var sx = 0; sx < samplesPerAxis; sx++)
            {
                var x = (int)((long)(frame.Width - 1) * sx / (samplesPerAxis - 1));
                var offset = ((long)y * frame.Width + x) * 4;
                var b = frame.Pixels[offset];
                var g = frame.Pixels[offset + 1];
                var r = frame.Pixels[offset + 2];
                maxChannel = Math.Max(maxChannel, Math.Max(r, Math.Max(g, b)));
                if (maxChannel > 12) return false;
            }
        }
        return true;
    }

    private static NativeRect GetMonitorBounds(IntPtr monitor)
    {
        if (monitor != IntPtr.Zero)
        {
            var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info)) return info.Monitor;
        }

        return new NativeRect
        {
            Left = 0,
            Top = 0,
            Right = GetSystemMetrics(SmCxScreen),
            Bottom = GetSystemMetrics(SmCyScreen)
        };
    }

    /// <summary>
    /// After the popup closes, put the game back in front. Fullscreen games minimise
    /// when another window takes focus, and on a cabinet there may be no mouse or
    /// Alt+Tab to get back to them.
    /// </summary>
    public static void TryRestoreGameWindow(IntPtr gameWindow)
    {
        if (!OperatingSystem.IsWindows() || gameWindow == IntPtr.Zero || !IsWindow(gameWindow)) return;
        try
        {
            if (IsIconic(gameWindow)) _ = ShowWindow(gameWindow, SwRestore);
            _ = BringToFront(gameWindow, topmost: false);
        }
        catch { /* Best effort only. */ }
    }

    /// <summary>
    /// Brings a Bridge window in front of a fullscreen game. Windows only lets the app that
    /// owns the foreground change it, so this briefly joins the foreground window's input
    /// queue (a standard technique) before raising the popup. Returns true if it is in front.
    /// </summary>
    public static bool BringToFront(IntPtr window) => BringToFront(window, topmost: true);

    /// <summary>
    /// Hands the foreground back to the game while a Bridge window still owns it (Windows only
    /// lets the foreground app pass it on). Called as the popup closes, before Windows would
    /// otherwise activate the next window in line, such as the LaunchBox window behind the game.
    /// </summary>
    public static bool ReturnToGame(IntPtr gameWindow)
    {
        if (!OperatingSystem.IsWindows() || gameWindow == IntPtr.Zero || !IsWindow(gameWindow)) return false;
        try
        {
            // Exclusive-fullscreen games (MAME's Direct3D mode) are minimised by Windows when
            // another window takes focus, and stop drawing until they are switched back to.
            // Restore it, then switch to it the way Alt+Tab does, which lets the game take its
            // display back; a plain SetForegroundWindow can leave the screen black.
            if (IsIconic(gameWindow)) _ = ShowWindow(gameWindow, SwRestore);
            SwitchToThisWindow(gameWindow, true);
        }
        catch { /* Fall through to the standard method. */ }
        BringToFront(gameWindow, topmost: false);
        return IsForeground(gameWindow) && !IsIconic(gameWindow);
    }

    /// <summary>True when the game is back: in front and not minimised.</summary>
    public static bool GameIsBack(IntPtr gameWindow)
        => OperatingSystem.IsWindows() && gameWindow != IntPtr.Zero && IsWindow(gameWindow) &&
           IsForeground(gameWindow) && !IsIconic(gameWindow);

    private static bool BringToFront(IntPtr window, bool topmost)
    {
        if (!OperatingSystem.IsWindows() || window == IntPtr.Zero) return false;
        try
        {
            var foreground = GetForegroundWindow();
            if (foreground == window) return true;
            var foregroundThread = GetWindowThreadProcessId(foreground, out _);
            var ourThread = GetCurrentThreadId();
            var attached = foregroundThread != 0 && foregroundThread != ourThread &&
                           AttachThreadInput(ourThread, foregroundThread, true);
            try
            {
                if (IsIconic(window)) _ = ShowWindow(window, SwRestore);
                _ = ShowWindow(window, SwShow);
                _ = SetWindowPos(window, topmost ? HwndTopmost : HwndTop, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpShowWindow);
                _ = BringWindowToTop(window);
                _ = SetForegroundWindow(window);
                _ = SetFocus(window);
            }
            finally
            {
                if (attached) _ = AttachThreadInput(ourThread, foregroundThread, false);
            }
            return GetForegroundWindow() == window;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Shows a Bridge window on top of everything without making it the active window, and stops
    /// clicks on it from activating it. The game stays active, so MAME does not minimise itself
    /// (it minimises its fullscreen window whenever another app becomes active).
    /// </summary>
    public static void ShowOnTopWithoutActivating(IntPtr window)
    {
        if (!OperatingSystem.IsWindows() || window == IntPtr.Zero) return;
        try
        {
            var style = GetWindowLongPtr(window, GwlExStyle).ToInt64();
            _ = SetWindowLongPtr(window, GwlExStyle, new IntPtr(style | WsExNoActivate | WsExTopmost));
            _ = SetWindowPos(window, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow);
        }
        catch { /* Best effort. */ }
    }

    public static bool IsForeground(IntPtr window)
        => OperatingSystem.IsWindows() && window != IntPtr.Zero && GetForegroundWindow() == window;

    /// <summary>"mame.exe — 'MAME: Virtua Cop [vcop]'" for the diagnostic log.</summary>
    public static string DescribeForegroundWindow()
    {
        if (!OperatingSystem.IsWindows()) return "(not Windows)";
        try
        {
            var window = GetForegroundWindow();
            if (window == IntPtr.Zero) return "(none)";
            _ = GetWindowThreadProcessId(window, out var processId);
            string exe;
            try
            {
                using var process = System.Diagnostics.Process.GetProcessById((int)processId);
                exe = process.ProcessName + ".exe";
            }
            catch { exe = $"process {processId}"; }
            var length = GetWindowTextLength(window);
            var title = new System.Text.StringBuilder(Math.Max(length + 1, 1));
            if (length > 0) _ = GetWindowText(window, title, title.Capacity);
            return $"{exe} — '{title}'";
        }
        catch (Exception ex)
        {
            return $"(unknown: {ex.Message})";
        }
    }

    internal enum CaptureMethod { Gpu, Gdi }

    private readonly record struct CapturedFrame(int Width, int Height, byte[] Pixels, IntPtr GameWindow, CaptureMethod Method, int MonitorX = 0, int MonitorY = 0);

    /// <summary>
    /// Returns the permanent local Screenshots folder, creating it if needed.
    /// The user's Pictures folder is preferred; LocalAppData is the fallback.
    /// </summary>
    public static string GetScreenshotsDirectory()
    {
        var errors = new List<Exception>();
        foreach (var directory in ScreenshotDirectoryCandidates())
        {
            try
            {
                Directory.CreateDirectory(directory);
                // Confirm the folder is writable before exposing it in Settings.
                var probe = Path.Combine(directory, $".bridge-write-test-{Guid.NewGuid():N}.tmp");
                using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
                File.Delete(probe);
                return directory;
            }
            catch (Exception ex)
            {
                errors.Add(ex);
            }
        }

        throw new IOException("Arcade League Desktop Companion could not create a writable Screenshots folder.", new AggregateException(errors));
    }

    private static IEnumerable<string> ScreenshotDirectoryCandidates()
    {
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (!string.IsNullOrWhiteSpace(pictures))
            yield return Path.Combine(pictures, "Arcade League Bridge", "Screenshots");

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localAppData))
            yield return Path.Combine(localAppData, "ArcadeLeagueBridge", "Screenshots");

        yield return Path.Combine(BridgeSettings.SettingsDirectory, "Screenshots");
    }

    private static string SaveScreenshotBytes(byte[] bytes, string extension, string baseName)
    {
        var errors = new List<Exception>();
        foreach (var directory in ScreenshotDirectoryCandidates())
        {
            var path = Path.Combine(directory, baseName + extension);
            try
            {
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(path, bytes);
                return path;
            }
            catch (Exception ex)
            {
                errors.Add(ex);
                TryDelete(path);
            }
        }

        throw new IOException("The screenshot was captured but could not be saved in the local Screenshots folder.", new AggregateException(errors));
    }

    private static void CaptureBgraPixels(int sourceX, int sourceY, int width, int height, byte[] output)
    {
        var screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero) throw new InvalidOperationException("Windows could not access the primary display.");
        IntPtr memoryDc = IntPtr.Zero;
        IntPtr compatibleBitmap = IntPtr.Zero;
        IntPtr previousObject = IntPtr.Zero;
        try
        {
            memoryDc = CreateCompatibleDC(screenDc);
            if (memoryDc == IntPtr.Zero) throw new InvalidOperationException("Windows could not create a screenshot surface.");
            compatibleBitmap = CreateCompatibleBitmap(screenDc, width, height);
            if (compatibleBitmap == IntPtr.Zero) throw new InvalidOperationException("Windows could not allocate a screenshot surface.");
            previousObject = SelectObject(memoryDc, compatibleBitmap);
            if (previousObject == IntPtr.Zero || previousObject == new IntPtr(-1))
                throw new InvalidOperationException("Windows could not prepare the screenshot surface.");
            if (!BitBlt(memoryDc, 0, 0, width, height, screenDc, sourceX, sourceY, Srccopy | CaptureBlt))
                throw new InvalidOperationException($"Windows could not capture the display (error {Marshal.GetLastWin32Error()}).");

            var info = new BitmapInfo
            {
                Header = new BitmapInfoHeader
                {
                    Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
                    Width = width,
                    Height = -height, // top-down rows match the preview orientation
                    Planes = 1,
                    BitCount = 32,
                    Compression = BiRgb,
                    SizeImage = (uint)output.Length
                }
            };
            var handle = GCHandle.Alloc(output, GCHandleType.Pinned);
            try
            {
                var lines = GetDIBits(screenDc, compatibleBitmap, 0, (uint)height,
                    handle.AddrOfPinnedObject(), ref info, DibRgbColors);
                if (lines != height)
                    throw new InvalidOperationException($"Windows returned an incomplete screenshot (error {Marshal.GetLastWin32Error()}).");
            }
            finally { handle.Free(); }
        }
        finally
        {
            if (previousObject != IntPtr.Zero && previousObject != new IntPtr(-1) && memoryDc != IntPtr.Zero)
                _ = SelectObject(memoryDc, previousObject);
            if (compatibleBitmap != IntPtr.Zero) _ = DeleteObject(compatibleBitmap);
            if (memoryDc != IntPtr.Zero) _ = DeleteDC(memoryDc);
            _ = ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    public static void TryDelete(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* Temporary-file cleanup must never prevent the player returning to the game. */ }
    }
}

/// <summary>Result of a capture: the saved file plus anything the player should be told.</summary>
public sealed record ScreenshotResult(string Path, int Width, int Height, bool LooksBlank, bool UsedLossyFallback)
{
    /// <summary>The window that was in front when the shortcut was pressed (normally the game).</summary>
    public IntPtr GameWindow { get; init; }
    public bool UsedGpuCapture { get; init; }
    /// <summary>Top-left corner of the captured monitor in desktop pixels (the popup covers it).</summary>
    public int MonitorX { get; init; }
    public int MonitorY { get; init; }
    /// <summary>The emulator and game Bridge detected, or null if none was recognised.</summary>
    public DetectedGame? DetectedGame { get; init; }

    public string? Warning =>
        LooksBlank
            ? "This screenshot looks completely black. The game may be blocking screen capture or still switching display mode. Press RETAKE; if it stays black, switch the game or emulator to borderless/windowed fullscreen."
            : UsedLossyFallback
                ? "This screen was too detailed to upload losslessly under the 15 MB limit, so a high-quality JPEG was saved instead."
                : null;
}
