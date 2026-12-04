using System.IO;

namespace WorkChatMini;

public partial class MainWindow
{
    private static string RetiredReadingLibraryPath =>
        Path.Combine(AppRuntime.DataDirectory, "Reading", "library.json");

    // Stands in for a shelf left by an older version. Self-test data directory only.
    private static byte[] SeedRetiredReadingData()
    {
        if (!AppRuntime.IsSelfTest)
            throw new InvalidOperationException("Seeding is only allowed in the isolated self-test profile.");
        Directory.CreateDirectory(Path.GetDirectoryName(RetiredReadingLibraryPath)!);
        if (!File.Exists(RetiredReadingLibraryPath))
            File.WriteAllText(RetiredReadingLibraryPath,
                "{\"Books\":[{\"Title\":\"Left by an older version\",\"Url\":\"https://example.org/novel/1\"}]}");
        return File.ReadAllBytes(RetiredReadingLibraryPath);
    }

    // Runs last, after every switch, tab and settings path has been exercised.
    private Task VerifyRetiredReadingHubSelfTest(byte[] seeded)
    {
        if (FindName("ReadingButton") is not null || FindName("ReadingHubOverlay") is not null ||
            TryFindResource("ReadingPixelIcon") is not null)
            throw new InvalidOperationException("Retired Reading Hub controls are still present.");
        string[] files = Directory.GetFiles(Path.GetDirectoryName(RetiredReadingLibraryPath)!);
        if (files.Length != 1 || !File.ReadAllBytes(RetiredReadingLibraryPath).AsSpan().SequenceEqual(seeded))
            throw new InvalidOperationException("Data left by the retired Reading Hub was changed.");
        return Task.CompletedTask;
    }
}
