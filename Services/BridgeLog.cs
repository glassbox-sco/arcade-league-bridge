using System.Diagnostics;
using System.Text;

namespace ArcadeLeagueBridge;

/// <summary>
/// A small diagnostic log, so problems on a player's machine (shortcut not firing,
/// capture failing, popup not appearing) leave a trace that can be sent for support.
/// Written to %LOCALAPPDATA%\ArcadeLeagueBridge\Logs\bridge.log; rolls over at 1 MB.
/// It records what Bridge did, never device tokens or other secrets.
/// </summary>
internal static class BridgeLog
{
    private const long MaxBytes = 1024 * 1024;
    private static readonly object Gate = new();

    public static string Folder => Path.Combine(BridgeSettings.SettingsDirectory, "Logs");
    public static string FilePath => Path.Combine(Folder, "bridge.log");

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message, Exception? exception = null)
        => Write("ERROR", exception is null ? message : $"{message}: {exception}");

    private static void Write(string level, string message)
    {
        try
        {
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
            lock (Gate)
            {
                Directory.CreateDirectory(Folder);
                var file = new FileInfo(FilePath);
                if (file.Exists && file.Length > MaxBytes)
                {
                    var old = FilePath + ".old";
                    File.Delete(old);
                    File.Move(FilePath, old);
                }
                File.AppendAllText(FilePath, line, Encoding.UTF8);
            }
        }
        catch
        {
            // Logging must never break the app.
        }
    }

    /// <summary>Opens the log folder in Explorer (creating the log if needed).</summary>
    public static void OpenFolder()
    {
        try
        {
            Info("Log folder opened from the tray menu.");
            Process.Start(new ProcessStartInfo { FileName = Folder, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Error("Could not open the log folder", ex);
        }
    }
}
