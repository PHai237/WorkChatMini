namespace WorkChatMini;

public sealed class BrowserShortcutEntry
{
    public string Name { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
}

// Rules for the new tab shortcuts. They are saved with the settings; no icon is ever downloaded.
internal static class BrowserShortcuts
{
    internal const int MaxCount = 12;
    internal const int MaxNameLength = 40;
    private const int MaxAddressLength = 2048;

    internal static List<BrowserShortcutEntry> CreateDefaults() => new()
    {
        new() { Name = "ChatGPT", Url = "https://chatgpt.com/" },
        new() { Name = "Gemini", Url = "https://gemini.google.com/" },
        new() { Name = "Gmail", Url = "https://mail.google.com/" },
        new() { Name = "GitHub", Url = "https://github.com/" },
        new() { Name = "Figma", Url = "https://www.figma.com/" }
    };

    // Null means the user never changed the shortcuts. Entries that cannot be used are dropped.
    internal static List<BrowserShortcutEntry>? Normalize(List<BrowserShortcutEntry>? saved) => saved?
        .Select(entry => entry is not null && TryAddress(entry.Url, out string url) && TryName(entry.Name, out string name)
            ? new BrowserShortcutEntry { Name = name, Url = url }
            : null)
        .OfType<BrowserShortcutEntry>()
        .Take(MaxCount)
        .ToList();

    internal static bool TryName(string? text, out string name)
    {
        name = (text ?? string.Empty).Trim();
        if (name.Length > MaxNameLength)
            name = name[..(char.IsHighSurrogate(name[MaxNameLength - 1]) ? MaxNameLength - 1 : MaxNameLength)];
        return name.Length > 0;
    }

    // Web addresses only. A bare host such as "example.com" is read as HTTPS.
    internal static bool TryAddress(string? text, out string url)
    {
        url = string.Empty;
        string value = (text ?? string.Empty).Trim();
        if (value.Length == 0 || value.Length > MaxAddressLength || value.Any(char.IsWhiteSpace))
            return false;
        if (!value.Contains("://", StringComparison.Ordinal))
        {
            // "mailto:name@host.com" and the like are other schemes, not hosts with a port.
            int dot = value.IndexOf('.');
            int colon = value.IndexOf(':');
            if (dot < 0 || colon >= 0 && colon < dot)
                return false;
            value = "https://" + value;
        }
        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) || uri.Host.Length == 0 || uri.UserInfo.Length > 0 ||
            uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            return false;
        url = uri.AbsoluteUri;
        return true;
    }
}
