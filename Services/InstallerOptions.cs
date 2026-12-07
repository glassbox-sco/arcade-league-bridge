using System.Text.Json;

namespace ArcadeLeagueBridge;

/// <summary>Consumes the choices made in the Windows installer exactly once.</summary>
internal static class InstallerOptions
{
    private static string OptionsPath => Path.Combine(BridgeSettings.SettingsDirectory, "installer-options.json");

    public static bool TryApply(BridgeSettings settings)
    {
        if (!File.Exists(OptionsPath)) return false;

        // Installer choices are initial-install defaults. Never overwrite a user's
        // saved preferences during an application upgrade or reinstall.
        if (settings.FirstRunCompleted)
        {
            try { File.Delete(OptionsPath); } catch { /* Safe to leave stale options; they will be ignored again. */ }
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(OptionsPath));
            var root = document.RootElement;

            if (root.TryGetProperty("runAtWindowsStartup", out var runAtStartup) &&
                runAtStartup.ValueKind is JsonValueKind.True or JsonValueKind.False)
                settings.RunAtWindowsStartup = runAtStartup.GetBoolean();

            if (root.TryGetProperty("startMinimizedToTray", out var startMinimized) &&
                startMinimized.ValueKind is JsonValueKind.True or JsonValueKind.False)
                settings.StartMinimizedToTray = startMinimized.GetBoolean();

            settings.FirstRunCompleted = true;
            File.Delete(OptionsPath);
            return true;
        }
        catch
        {
            // Keep startup safe and use the app's defaults if installer options
            // cannot be read. The file is left in place for diagnosis/retry.
            return false;
        }
    }
}
