using System.IO;
using System.Reflection;

namespace WorkChatMini;

internal static class AppRuntime
{
    internal static bool IsSelfTest { get; private set; }
    // The small process that waits for the global key while WorkChat is stopped (ParkedHost).
    internal static bool IsParked { get; private set; }
    internal static string ParkedKeyId { get; private set; } = string.Empty;
    // quick | full | benchmark | capture. "stress" is the name older installed runners use for the full run.
    internal static string SelfTestMode { get; private set; } = "quick";
    internal static IReadOnlyList<string> SelfTestCaseFilter { get; private set; } = Array.Empty<string>();
    internal static int? SelfTestShuffleSeed { get; private set; }
    internal static string DataDirectory { get; private set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WorkChatMini");

    internal static string ExecutableDirectory => Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
    internal static string VersionText
    {
        get
        {
            Version? version = Assembly.GetExecutingAssembly().GetName().Version;
            if (version is null)
                return "unknown";
            return version.Revision > 0 ? version.ToString(4) : version.ToString(3);
        }
    }
    internal static string BuildText => Assembly.GetExecutingAssembly()
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? VersionText;

    // Populated by GitHub Actions at build time. Empty for local/offline builds.
    internal static string DefaultUpdateFeedUrl => Assembly.GetExecutingAssembly()
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(attribute => attribute.Key == "WorkChatUpdateFeedUrl")?.Value ?? string.Empty;

    // Base64 SubjectPublicKeyInfo of the release signing key; empty = unsigned feeds are accepted.
    internal static string UpdatePublicKey => Assembly.GetExecutingAssembly()
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(attribute => attribute.Key == "WorkChatUpdatePublicKey")?.Value?.Trim() ?? string.Empty;

    private static string ArgumentAfter(string[] args, string name)
    {
        int index = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : string.Empty;
    }

    internal static void Configure(string[] args)
    {
        IsSelfTest = args.Any(a => string.Equals(a, "--selftest", StringComparison.OrdinalIgnoreCase));
        IsParked = !IsSelfTest && args.Any(a => string.Equals(a, ParkedHost.Argument, StringComparison.OrdinalIgnoreCase));
        ParkedKeyId = IsParked ? ArgumentAfter(args, ParkedHost.Argument) : string.Empty;
        if (IsSelfTest)
        {
            string mode = ArgumentAfter(args, "--selftest").ToLowerInvariant();
            SelfTestMode = mode is "full" or "benchmark" or "stress" or "capture" or "lifecycle" ? mode : "quick";
            SelfTestCaseFilter = ArgumentAfter(args, "--case")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            SelfTestShuffleSeed = int.TryParse(ArgumentAfter(args, "--shuffle"), out int seed) && seed != 0 ? seed : null;
            DataDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WorkChatMini-SelfTest");
        }
    }
}
