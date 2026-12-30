using System.IO;
using System.Text.RegularExpressions;

namespace WorkChatMini;

// The single EXE unpacks its .NET files into %TEMP%\.net\WorkChatMini\<id>, about 170 MB for every version, and
// .NET never removes the old ones. Only folders of that exact shape next to the running one are touched.
internal static class OldRuntimeFiles
{
    private static readonly TimeSpan Unused = TimeSpan.FromDays(1);

    internal static (int Folders, long Bytes) Remove(string runningFrom, DateTime utcNow)
    {
        var own = new DirectoryInfo(Path.TrimEndingDirectorySeparator(Path.GetFullPath(runningFrom)));
        if (own.Parent is not { Name: "WorkChatMini", Parent.Name: ".net" } home)
            return default;
        int folders = 0;
        long bytes = 0;
        foreach (DirectoryInfo old in home.GetDirectories())
        {
            if (string.Equals(old.Name, own.Name, StringComparison.OrdinalIgnoreCase) || utcNow - old.LastWriteTimeUtc < Unused ||
                old.Attributes.HasFlag(FileAttributes.ReparsePoint) || !Regex.IsMatch(old.Name, @"^[\w+=~-]{6,64}(\.old)?$"))
                continue;
            try
            {
                long size = old.EnumerateFiles("*", SearchOption.AllDirectories).Sum(file => file.Length);
                // Windows refuses to rename a folder that another running version uses, before anything is deleted.
                if (!old.Name.EndsWith(".old", StringComparison.Ordinal))
                    old.MoveTo(old.FullName + ".old");
                old.Delete(recursive: true);
                folders++;
                bytes += size;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return (folders, bytes);
    }

    internal static void RemoveInBackground() => _ = Task.Run(() =>
    {
        try
        {
            (int folders, long bytes) = Remove(AppContext.BaseDirectory, DateTime.UtcNow);
            AppLogger.Info("APP", $"Old .NET files removed | folders={folders} | freedMiB={bytes / 1048576}");
        }
        catch (Exception ex)
        {
            AppLogger.Warn("APP", $"Old .NET files not removed | {ex.GetType().Name}");
        }
    });
}
