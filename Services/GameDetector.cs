using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ArcadeLeagueBridge;

public enum EmulatorKind { Mame, HbMame, FbNeo, RetroArch }

/// <summary>What Bridge worked out about the game on screen when the shortcut was pressed.</summary>
public sealed record DetectedGame(EmulatorKind Emulator, string EmulatorLabel, string? RomName, string? GameTitle, string Source)
{
    public bool HasRom => !string.IsNullOrWhiteSpace(RomName);
    public string DisplayName => !string.IsNullOrWhiteSpace(GameTitle) ? GameTitle! : RomName ?? "Unknown game";
}

/// <summary>
/// Detects which arcade game is running in MAME, HBMAME, FinalBurn Neo or RetroArch
/// (MAME / HBMAME / FBNeo cores). Every emulator exposes the game differently, so each
/// has an ordered list of sources, most reliable first:
///
///  • MAME / HBMAME: the window title ("MAME: Ms. Pac-Man [mspacman]"), which follows
///    games picked from MAME's own menu; then the command line ("mame.exe mspacman").
///  • FinalBurn Neo: the command line ("fbneo64.exe mspacman -w"), then the window title.
///  • RetroArch: the command line used by frontends ("-L cores\mame_libretro.dll
///    roms\mspacman.zip"); then RetroArch's network command interface (GET_STATUS),
///    which follows games loaded from RetroArch's own menu when network commands are
///    enabled; then RetroArch's content history if it was written during this session.
///
/// Detection never sends anything anywhere; it only reads local process information.
/// </summary>
internal static class GameDetector
{
    private static readonly Regex RomPattern = new("^[a-z0-9_]{1,32}$", RegexOptions.Compiled);
    private static readonly Regex BracketRomPattern = new(@"\[(?<rom>[A-Za-z0-9_]{1,32})\]", RegexOptions.Compiled);
    private static readonly Regex RetroArchStatusPattern = new(
        @"^GET_STATUS\s+(?:PLAYING|PAUSED)\s+(?<system>[^,]*),(?<content>[^,\r\n]+)", RegexOptions.Compiled);
    private static readonly string[] ContentExtensions = [".zip", ".7z", ".chd", ".cue", ".rar"];

    // MAME options whose next argument is a value, so it must not be mistaken for the ROM name.
    private static readonly HashSet<string> MameValueOptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "rompath", "rp", "hashpath", "hash_directory", "samplepath", "sp", "artpath", "artwork_directory",
        "ctrlrpath", "ctrlr_directory", "inipath", "fontpath", "cheatpath", "crosshairpath", "pluginspath",
        "languagepath", "swpath", "homepath", "cfg_directory", "nvram_directory", "input_directory",
        "state_directory", "snapshot_directory", "diff_directory", "comment_directory", "share_directory",
        "video", "vd", "keyboardprovider", "mouseprovider", "joystickprovider", "lightgunprovider", "uifont",
        "ui", "resolution", "r", "view", "effect", "bgfx_screen_chains", "bgfx_backend", "bgfx_shadow_mask",
        "state", "autoboot_command", "ab", "autoboot_script", "script", "autoboot_delay", "playback", "pb",
        "record", "rec", "snapname", "snapsize", "mngwrite", "aviwrite", "wavwrite", "keymap_file", "ctrlr",
        "language", "lang", "sound", "samplerate", "sr", "volume", "vol", "speed", "numscreens", "prescale",
        "plugin", "noplugin", "seconds_to_run", "str", "bios", "frameskip", "fs", "audio_latency",
        "joystick_map", "joymap", "joystick_deadzone", "joy_deadzone", "jdz", "joystick_saturation",
        "joy_saturation", "jsat", "natural", "glsl_shader_mame0", "glsl_shader_screen0", "screen", "aspect",
        "monitorprovider", "output", "priority", "profile", "refreshspeed"
    };

    // RetroArch options whose next argument is a value.
    private static readonly HashSet<string> RetroArchValueOptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "-L", "--libretro", "-c", "--config", "--appendconfig", "-s", "--save", "-S", "--savestate",
        "-r", "--record", "--recordconfig", "--size", "-d", "--device", "-P", "--bsvplay", "-R", "--bsvrecord",
        "--port", "--subsystem", "--max-frames", "--max-frames-ss-path", "--nick", "--log-file", "-e",
        "--entryslot", "--set-shader", "--connect", "--host", "--stateless", "--check-frames"
    };

    public static DetectedGame? Detect(IntPtr foregroundWindow, int retroArchPort = 55355)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            var process = FromWindow(foregroundWindow) ?? FromRunningEmulators();
            return process is null ? null : Identify(process, retroArchPort);
        }
        catch
        {
            // Detection is a convenience. It must never stop a screenshot being taken.
            return null;
        }
    }

    private sealed record EmulatorProcess(EmulatorKind Kind, string ExePath, string WindowTitle, string? CommandLine, DateTime? StartTimeUtc);

    private static EmulatorKind? Classify(string exeName)
    {
        var name = Path.GetFileNameWithoutExtension(exeName).ToLowerInvariant();
        if (name.Contains("hbmame")) return EmulatorKind.HbMame;
        if (name.Contains("retroarch")) return EmulatorKind.RetroArch;
        if (name.Contains("fbneo") || name.Contains("fbalpha") || name is "fba" or "fba64" or "fba32") return EmulatorKind.FbNeo;
        if (name.Contains("mame")) return EmulatorKind.Mame;
        return null;
    }

    private static EmulatorProcess? FromWindow(IntPtr window)
    {
        if (window == IntPtr.Zero) return null;
        _ = GetWindowThreadProcessId(window, out var processId);
        if (processId == 0 || processId == (uint)Environment.ProcessId) return null;
        return Describe(processId, window);
    }

    /// <summary>
    /// Fallback when the window in front is not an emulator (for example Bridge itself
    /// during a Retake): use the one running emulator, if there is exactly one.
    /// </summary>
    private static EmulatorProcess? FromRunningEmulators()
    {
        var found = new List<(uint Id, IntPtr Window)>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.Id == Environment.ProcessId) continue;
                    if (Classify(process.ProcessName) is null) continue;
                    var window = process.MainWindowHandle;
                    if (window == IntPtr.Zero) continue;
                    found.Add(((uint)process.Id, window));
                }
                catch { /* Process exited or access denied. */ }
            }
        }
        return found.Count == 1 ? Describe(found[0].Id, found[0].Window) : null;
    }

    private static EmulatorProcess? Describe(uint processId, IntPtr window)
    {
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var exePath = GetProcessImagePath(handle);
            if (string.IsNullOrWhiteSpace(exePath)) return null;
            var kind = Classify(exePath);
            if (kind is null) return null;

            DateTime? started = null;
            if (GetProcessTimes(handle, out var creation, out _, out _, out _))
                started = DateTime.FromFileTimeUtc(creation);

            return new EmulatorProcess(kind.Value, exePath, GetWindowTitle(window), GetCommandLine(handle), started);
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private static DetectedGame? Identify(EmulatorProcess process, int retroArchPort)
    {
        var args = SplitCommandLine(process.CommandLine);
        switch (process.Kind)
        {
            case EmulatorKind.Mame:
            case EmulatorKind.HbMame:
            {
                var label = process.Kind == EmulatorKind.HbMame ? "HBMAME" : "MAME";
                var (titleRom, titleName) = FromMameStyleTitle(process.WindowTitle);
                if (titleRom is not null) return new DetectedGame(process.Kind, label, titleRom, titleName, "window title");
                var argRom = FirstPositional(args, name => MameValueOptions.Contains(name.TrimStart('-')));
                return argRom is null
                    ? new DetectedGame(process.Kind, label, null, null, "emulator only")
                    : Build(process.Kind, label, argRom, "command line");
            }
            case EmulatorKind.FbNeo:
            {
                var argRom = FirstPositional(args, name => name is "-r" or "-R");
                if (argRom is not null) return Build(process.Kind, "FinalBurn Neo", argRom, "command line");
                var (titleRom, titleName) = FromMameStyleTitle(process.WindowTitle);
                if (titleRom is not null) return new DetectedGame(process.Kind, "FinalBurn Neo", titleRom, titleName, "window title");
                var plainTitle = CleanFbNeoTitle(process.WindowTitle);
                return new DetectedGame(process.Kind, "FinalBurn Neo", null, plainTitle, plainTitle is null ? "emulator only" : "window title");
            }
            case EmulatorKind.RetroArch:
            {
                var core = CoreFromArgs(args);
                var label = core is null ? "RetroArch" : $"RetroArch · {CoreLabel(core)}";

                var content = RetroArchContentFromArgs(args);
                if (content is not null) return Build(process.Kind, label, content, "command line");

                var status = QueryRetroArchStatus(retroArchPort);
                if (status is not null) return Build(process.Kind, core is null && status.Value.System.Length > 0 ? $"RetroArch · {CoreLabel(status.Value.System)}" : label, status.Value.Content, "RetroArch network command");

                var history = FromRetroArchHistory(process);
                if (history is not null)
                {
                    var historyLabel = core is null && history.Value.Core is not null ? $"RetroArch · {history.Value.Core}" : label;
                    return Build(process.Kind, historyLabel, history.Value.Content, "RetroArch content history");
                }

                var (titleRom, titleName) = FromMameStyleTitle(process.WindowTitle);
                if (titleRom is not null) return new DetectedGame(process.Kind, label, titleRom, titleName, "window title");
                return new DetectedGame(process.Kind, label, null, null, "emulator only");
            }
            default:
                return null;
        }
    }

    /// <summary>Turns a ROM name or content path into a detection; non-ROM-like names become a title.</summary>
    private static DetectedGame Build(EmulatorKind kind, string label, string value, string source)
    {
        var name = value.Trim().Trim('"');
        var hashIndex = name.IndexOf('#');          // RetroArch archive entries: "game.zip#inner.bin"
        if (hashIndex > 0) name = name[..hashIndex];
        if (name.Contains('\\') || name.Contains('/') || HasContentExtension(name))
            name = Path.GetFileNameWithoutExtension(name);
        var lower = name.ToLowerInvariant();
        return RomPattern.IsMatch(lower)
            ? new DetectedGame(kind, label, lower, null, source)
            : new DetectedGame(kind, label, null, name, source);
    }

    private static (string? Rom, string? Title) FromMameStyleTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return (null, null);
        var matches = BracketRomPattern.Matches(title);
        if (matches.Count == 0) return (null, null);
        var match = matches[^1];
        var rom = match.Groups["rom"].Value.ToLowerInvariant();
        if (!RomPattern.IsMatch(rom)) return (null, null);

        // "MAME: Ms. Pac-Man [mspacman]" -> "Ms. Pac-Man"
        var before = title[..match.Index];
        var colon = before.IndexOf(": ", StringComparison.Ordinal);
        var name = (colon >= 0 ? before[(colon + 2)..] : before).Trim(' ', '-', '|', '•');
        return (rom, name.Length > 0 ? name : null);
    }

    private static string? CleanFbNeoTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return null;
        var parts = Regex.Split(title, @"\s+[-|•]\s+")
            .Select(part => part.Trim())
            .Where(part => part.Length > 0 &&
                           !part.Contains("finalburn", StringComparison.OrdinalIgnoreCase) &&
                           !part.Contains("fbneo", StringComparison.OrdinalIgnoreCase) &&
                           !part.StartsWith("fps", StringComparison.OrdinalIgnoreCase))
            .ToList();
        return parts.Count == 1 ? parts[0] : null;
    }

    private static string? FirstPositional(IReadOnlyList<string> args, Func<string, bool> takesValue)
    {
        for (var i = 1; i < args.Count; i++)
        {
            var arg = args[i];
            if (arg.StartsWith('-'))
            {
                if (takesValue(arg)) i++;
                continue;
            }
            var candidate = arg.Trim('"');
            if (candidate.Contains('\\') || candidate.Contains('/') || HasContentExtension(candidate))
            {
                if (HasContentExtension(candidate)) return candidate;
                continue;
            }
            if (RomPattern.IsMatch(candidate.ToLowerInvariant())) return candidate;
        }
        return null;
    }

    private static string? CoreFromArgs(IReadOnlyList<string> args)
    {
        for (var i = 1; i < args.Count - 1; i++)
        {
            if (args[i] is "-L" or "--libretro")
            {
                var file = Path.GetFileNameWithoutExtension(args[i + 1].Trim('"')).ToLowerInvariant();
                return file.EndsWith("_libretro", StringComparison.Ordinal) ? file[..^"_libretro".Length] : file;
            }
        }
        return null;
    }

    private static string CoreLabel(string core) => core.ToLowerInvariant() switch
    {
        "mame" or "mame_libretro" => "MAME core",
        "hbmame" => "HBMAME core",
        "fbneo" or "fbalpha" or "fbalpha2012" => "FBNeo core",
        var other when other.StartsWith("mame") => $"{other.Replace('_', ' ').ToUpperInvariant()} core",
        var other => $"{other} core"
    };

    private static string? RetroArchContentFromArgs(IReadOnlyList<string> args)
    {
        for (var i = 1; i < args.Count; i++)
        {
            var arg = args[i];
            if (arg.StartsWith('-'))
            {
                if (RetroArchValueOptions.Contains(arg)) i++;
                continue;
            }
            var candidate = arg.Trim('"');
            var hashIndex = candidate.IndexOf('#');
            var pathPart = hashIndex > 0 ? candidate[..hashIndex] : candidate;
            if (HasContentExtension(pathPart)) return candidate;
            var extension = Path.GetExtension(pathPart);
            if (Path.IsPathRooted(pathPart) && extension.Length > 0 &&
                !extension.Equals(".cfg", StringComparison.OrdinalIgnoreCase) &&
                !extension.Equals(".dll", StringComparison.OrdinalIgnoreCase) &&
                !extension.Equals(".exe", StringComparison.OrdinalIgnoreCase))
                return candidate;
        }
        return null;
    }

    private static (string System, string Content)? QueryRetroArchStatus(int port)
    {
        if (port <= 0 || port > 65535) return null;
        try
        {
            using var udp = new UdpClient(AddressFamily.InterNetwork);
            udp.Client.ReceiveTimeout = 350;
            udp.Connect(IPAddress.Loopback, port);
            var request = Encoding.ASCII.GetBytes("GET_STATUS\n");
            udp.Send(request, request.Length);
            IPEndPoint? remote = null;
            var reply = Encoding.UTF8.GetString(udp.Receive(ref remote));
            var match = RetroArchStatusPattern.Match(reply.Trim());
            if (!match.Success) return null;
            var content = match.Groups["content"].Value.Trim();
            return content.Length == 0 ? null : (match.Groups["system"].Value.Trim(), content);
        }
        catch
        {
            // Network commands are disabled (the default) or RetroArch did not answer.
            return null;
        }
    }

    private static (string Content, string? Core)? FromRetroArchHistory(EmulatorProcess process)
    {
        var folder = Path.GetDirectoryName(process.ExePath);
        if (folder is null) return null;
        var candidates = new[]
        {
            Path.Combine(folder, "playlists", "builtin", "content_history.lpl"),
            Path.Combine(folder, "content_history.lpl")
        };
        foreach (var file in candidates)
        {
            try
            {
                if (!File.Exists(file)) continue;
                // Only trust history written while this RetroArch session has been running;
                // otherwise it may describe a game played on another day.
                if (process.StartTimeUtc is { } started && File.GetLastWriteTimeUtc(file) < started.AddSeconds(-5)) continue;

                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var document = JsonDocument.Parse(stream);
                if (!document.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) continue;
                foreach (var item in items.EnumerateArray())
                {
                    if (!item.TryGetProperty("path", out var path) || path.GetString() is not { Length: > 0 } contentPath) continue;
                    var core = item.TryGetProperty("core_name", out var coreName) ? coreName.GetString() : null;
                    return (contentPath, string.IsNullOrWhiteSpace(core) ? null : core);
                }
            }
            catch { /* Unreadable or partly written history. */ }
        }
        return null;
    }

    private static bool HasContentExtension(string value)
        => ContentExtensions.Any(extension => value.EndsWith(extension, StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<string> SplitCommandLine(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return [];
        var argv = CommandLineToArgvW(commandLine, out var count);
        if (argv == IntPtr.Zero) return [];
        try
        {
            var result = new List<string>(count);
            for (var i = 0; i < count; i++)
                result.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size)) ?? string.Empty);
            return result;
        }
        finally
        {
            LocalFree(argv);
        }
    }

    private static string GetWindowTitle(IntPtr window)
    {
        if (window == IntPtr.Zero) return string.Empty;
        var length = GetWindowTextLength(window);
        if (length <= 0) return string.Empty;
        var builder = new StringBuilder(length + 1);
        _ = GetWindowText(window, builder, builder.Capacity);
        return builder.ToString();
    }

    private static string? GetProcessImagePath(IntPtr process)
    {
        var builder = new StringBuilder(1024);
        var size = builder.Capacity;
        return QueryFullProcessImageName(process, 0, builder, ref size) ? builder.ToString() : null;
    }

    /// <summary>Reads another process's command line (Windows 8.1+; same-user processes).</summary>
    private static string? GetCommandLine(IntPtr process)
    {
        const int processCommandLineInformation = 60;
        const int statusInfoLengthMismatch = unchecked((int)0xC0000004);
        var size = 2048;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                var status = NtQueryInformationProcess(process, processCommandLineInformation, buffer, size, out var needed);
                if (status == statusInfoLengthMismatch && needed > size) { size = needed; continue; }
                if (status < 0) return null;
                var lengthBytes = (ushort)Marshal.ReadInt16(buffer);
                var text = Marshal.ReadIntPtr(buffer, IntPtr.Size);   // UNICODE_STRING.Buffer
                return text == IntPtr.Zero ? null : Marshal.PtrToStringUni(text, lengthBytes / 2);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        return null;
    }

    private const uint ProcessQueryLimitedInformation = 0x1000;

    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int maxCount);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr window);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inheritHandle, uint processId);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessTimes(IntPtr process, out long creation, out long exit, out long kernel, out long user);
    [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(IntPtr process, int informationClass, IntPtr information, int length, out int returnLength);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CommandLineToArgvW(string commandLine, out int count);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
}
