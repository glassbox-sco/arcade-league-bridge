using Microsoft.Win32;
using System.Reflection;

namespace ArcadeLeagueBridge;

/// <summary>Manages per-user Windows sign-in startup without requiring elevation.</summary>
internal static class WindowsStartupRegistration
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "ArcadeLeagueBridge";

    public static void Apply(bool enabled)
    {
        if (!OperatingSystem.IsWindows()) return;
        using var runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);

        if (runKey is null)
            throw new InvalidOperationException("Windows could not open the current-user startup registry key.");

        if (enabled)
            runKey.SetValue(ValueName, BuildStartupCommand(), RegistryValueKind.String);
        else
            runKey.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    private static string BuildStartupCommand()
    {
        var processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath))
        {
            // When launched via `dotnet run`, register both dotnet.exe and the
            // application assembly. Published installations use the app EXE.
            if (string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase))
            {
                var assemblyPath = Assembly.GetEntryAssembly()?.Location;
                if (!string.IsNullOrWhiteSpace(assemblyPath))
                    return $"\"{processPath}\" \"{assemblyPath}\" --startup";
            }

            return $"\"{processPath}\" --startup";
        }

        var fallbackPath = Path.Combine(AppContext.BaseDirectory, "ArcadeLeagueBridge.exe");
        return $"\"{fallbackPath}\" --startup";
    }
}
