using System.IO;
using System.Runtime.InteropServices;

namespace WorkChatMini;

// 2.62.0 gave the app a new name. An in-app update replaces only the EXE, so the Start menu and
// desktop shortcuts would keep the old one. Only a shortcut that opens this very EXE is renamed.
internal static class ShortcutRename
{
    internal const string OldName = "WorkChat Mini.lnk";
    internal const string NewName = "Tapple.lnk";

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    internal static void Run()
    {
        if (AppRuntime.IsSelfTest || Environment.ProcessPath is not { } executable)
            return;
        int renamed = 0;
        foreach (Environment.SpecialFolder place in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.DesktopDirectory })
        {
            try
            {
                if (RenameIn(Environment.GetFolderPath(place), executable))
                    renamed++;
            }
            catch (Exception ex)
            {
                // A shortcut with the old name still works; nothing else depends on this.
                AppLogger.Warn("APP", $"Shortcut kept its old name | place={place} | {ex.Message}");
            }
        }
        if (renamed == 0)
            return;
        AppLogger.Info("APP", $"Shortcuts renamed | count={renamed}");
        // Explorer caches the icon of an EXE by its path, so it has to be told that it changed.
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }

    internal static bool RenameIn(string folder, string executable)
    {
        string old = Path.Combine(folder, OldName), renamed = Path.Combine(folder, NewName);
        if (string.IsNullOrEmpty(folder) || !File.Exists(old) || File.Exists(renamed) ||
            !string.Equals(ReadTarget(old), executable, StringComparison.OrdinalIgnoreCase))
            return false;
        File.Move(old, renamed);
        return true;
    }

    private static dynamic Shell() =>
        Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!)!;

    internal static dynamic Open(string shortcut) => Shell().CreateShortcut(shortcut);

    internal static string ReadTarget(string shortcut) => (string)Open(shortcut).TargetPath;

    internal static void CreateForTest(string shortcut, string target)
    {
        dynamic link = Shell().CreateShortcut(shortcut);
        link.TargetPath = target;
        link.Save();
    }
}
