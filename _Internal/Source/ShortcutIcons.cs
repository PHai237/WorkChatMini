using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace WorkChatMini;

// The icon Windows shows for Tapple outside its own window. Explorer remembers an EXE's icon by path,
// so an update that keeps the path keeps the old picture on screen. The app's own shortcuts therefore
// point to an .ico file with a name of its own for every look, which also lets them follow the season.
internal static class ShortcutIcons
{
    // Raise the number when Assets/tapple.ico changes, so that the file gets a new name.
    private const string DefaultFile = "tapple-1.ico";
    // The names the app, its installers and Windows' "Pin to taskbar" have used.
    private static readonly string[] Names = { "Tapple.lnk", "WorkChat Mini.lnk", "WorkChatMini.lnk" };
    private static readonly object Gate = new();

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern void SHChangeNotify(int eventId, uint flags, string? item1, IntPtr item2);

    // The Windows shell needs a single-threaded apartment and takes a moment, so not on the UI thread.
    internal static Thread? Apply(Season? season)
    {
        if (AppRuntime.IsSelfTest || Environment.ProcessPath is not { } executable)
            return null;
        var worker = new Thread(() =>
        {
            lock (Gate)
                ApplyEverywhere(season, executable);
        }) { IsBackground = true, Name = "Tapple shortcut icons" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return worker;
    }

    private static void ApplyEverywhere(Season? season, string executable)
    {
        try
        {
            string icon = WriteIcon(season, Path.Combine(AppRuntime.DataDirectory, "Icons"));
            int changed = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar")
            }.Sum(folder => ApplyIn(folder, executable, icon));
            if (changed > 0)
                AppLogger.Info("APP", $"Shortcut icons changed | count={changed} | season={season?.Id ?? "none"}");
        }
        catch (Exception ex)
        {
            // The shortcuts keep working with the picture they had.
            AppLogger.Warn("APP", $"Shortcut icons not changed | {ex.Message}");
        }
    }

    internal static string WriteIcon(Season? season, string folder)
    {
        string name = season is null ? DefaultFile : $"tapple-{season.Year}-{season.Part.ToLowerInvariant()}.ico";
        string path = Path.Combine(folder, name);
        string resource = season is null ? "tapple.ico" : $"Season/{season.Id}/tapple.ico";
        using Stream input = System.Windows.Application.GetResourceStream(new Uri($"pack://application:,,,/Assets/{resource}")).Stream;
        if (File.Exists(path) && new FileInfo(path).Length == input.Length)
            return path;
        Directory.CreateDirectory(folder);
        using var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        input.CopyTo(output);
        return path;
    }

    // Only shortcuts that open this very EXE are touched, and only their picture.
    internal static int ApplyIn(string folder, string executable, string icon)
    {
        int changed = 0;
        foreach (string file in Names.Select(name => Path.Combine(folder, name)).Where(File.Exists))
        {
            dynamic link = ShortcutRename.Open(file);
            string wanted = icon + ",0";
            if (!string.Equals((string)link.TargetPath, executable, StringComparison.OrdinalIgnoreCase) ||
                string.Equals((string)link.IconLocation, wanted, StringComparison.OrdinalIgnoreCase))
                continue;
            link.IconLocation = wanted;
            link.Save();
            SHChangeNotify(0x00002000, 0x0005, file, IntPtr.Zero); // SHCNE_UPDATEITEM, SHCNF_PATHW
            changed++;
        }
        return changed;
    }
}
