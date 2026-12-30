using System.IO;
using System.Text.Json;

namespace WorkChatMini;

// An update that is downloaded and checked but not installed yet. Whoever only shuts the PC down never exits Tapple,
// so the next start installs it first. It is tried once: a failure leads back to the version that was there.
internal static class ReadyUpdate
{
    private static string Note => Path.Combine(AppUpdatePackage.WorkDirectory, "ready.json");

    internal static void Remember(PreparedAppUpdate update)
    {
        try
        {
            Directory.CreateDirectory(AppUpdatePackage.WorkDirectory);
            File.WriteAllText(Note, JsonSerializer.Serialize(update));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLogger.Info("UPDATE", $"Not kept for the next start | {ex.GetType().Name}");
        }
    }

    internal static void Forget()
    {
        try { File.Delete(Note); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // Null unless it is newer than the running version and lies where Tapple prepares its updates.
    internal static PreparedAppUpdate? Take(string installedVersion)
    {
        try
        {
            if (!File.Exists(Note))
                return null;
            PreparedAppUpdate? update = JsonSerializer.Deserialize<PreparedAppUpdate>(File.ReadAllText(Note));
            Forget();
            return update is { Version: not null, StagedExecutable: not null, Sha256: not null } && !File.Exists(Note) &&
                AppUpdatePackage.IsNewerVersion(update.Version, installedVersion) &&
                AppUpdatePackage.IsPrepared(update) && File.Exists(update.StagedExecutable) ? update : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or FormatException)
        {
            Forget();
            return null;
        }
    }

    // True when the installer runs and this process has to leave; the new version opens by itself.
    internal static bool InstallAtStart()
    {
        if (AppRuntime.IsSelfTest || Take(AppUpdateWindow.InstalledVersion) is not { } update)
            return false;
        try
        {
            AppUpdatePackage.LaunchInstaller(update);
            AppLogger.Info("UPDATE", $"Installing at start | version={update.Version}");
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Warn("UPDATE", $"Not installed at start | {ex.Message}");
            return false;
        }
    }
}
