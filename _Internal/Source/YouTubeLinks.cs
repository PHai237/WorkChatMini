namespace WorkChatMini;

// Parsing helpers for the "recently watched" list. Only https YouTube links with a plausible id are accepted.
internal static class YouTubeLinks
{
    internal static bool TryGetVideo(string? url, out string id, out bool isShort)
    {
        id = string.Empty;
        isShort = false;
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps)
            return false;
        string host = uri.Host.ToLowerInvariant();
        string candidate = string.Empty;
        if (host == "youtu.be")
        {
            candidate = uri.AbsolutePath.Trim('/');
        }
        else if (host == "youtube.com" || host.EndsWith(".youtube.com", StringComparison.Ordinal))
        {
            string path = uri.AbsolutePath;
            if (path.StartsWith("/shorts/", StringComparison.Ordinal))
            {
                candidate = path["/shorts/".Length..].Trim('/');
                isShort = true;
            }
            else if (path == "/watch")
            {
                candidate = QueryValue(uri.Query, "v");
            }
        }
        int slash = candidate.IndexOf('/');
        if (slash >= 0)
            candidate = candidate[..slash];
        if (candidate.Length is < 6 or > 20)
            return false;
        foreach (char c in candidate)
            if (!(char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
                return false;
        id = candidate;
        return true;
    }

    internal static string BuildUrl(string id, bool isShort, bool mobile)
    {
        string host = mobile ? "m.youtube.com" : "www.youtube.com";
        return isShort ? $"https://{host}/shorts/{id}" : $"https://{host}/watch?v={id}";
    }

    internal static bool IsYouTube(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps &&
        (uri.Host.Equals("youtube.com", StringComparison.OrdinalIgnoreCase) ||
         uri.Host.EndsWith(".youtube.com", StringComparison.OrdinalIgnoreCase));

    // The same video page, starting at the given second. Other pages and the first seconds of a
    // video keep their address.
    internal static string WithPosition(string url, int seconds)
    {
        if (seconds < 5 || !TryGetVideo(url, out _, out bool isShort) || isShort || !IsYouTube(url))
            return url;
        var uri = new Uri(url, UriKind.Absolute);
        IEnumerable<string> kept = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(part => !part.StartsWith("t=", StringComparison.Ordinal) && !part.StartsWith("start=", StringComparison.Ordinal));
        return $"{uri.GetLeftPart(UriPartial.Path)}?{string.Join('&', kept.Append($"t={seconds}s"))}";
    }

    // "(3) Song - YouTube" -> "Song"; the bare site title becomes empty so callers can fall back.
    internal static string CleanTitle(string? raw)
    {
        string title = raw?.Trim() ?? string.Empty;
        if (title.StartsWith('('))
        {
            int close = title.IndexOf(')');
            if (close > 1 && title[1..close].All(char.IsDigit))
                title = title[(close + 1)..].TrimStart();
        }
        const string suffix = " - YouTube";
        if (title.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            title = title[..^suffix.Length].TrimEnd();
        return title.Equals("YouTube", StringComparison.OrdinalIgnoreCase) ? string.Empty : title;
    }

    internal static void VerifySelfTest()
    {
        if (!TryGetVideo("https://m.youtube.com/watch?v=dQw4w9WgXcQ&t=10", out string id, out bool isShort) ||
            id != "dQw4w9WgXcQ" || isShort ||
            !TryGetVideo("https://youtu.be/dQw4w9WgXcQ?si=x", out id, out _) || id != "dQw4w9WgXcQ" ||
            !TryGetVideo("https://www.youtube.com/shorts/abcDEF12345", out id, out isShort) || !isShort || id != "abcDEF12345" ||
            TryGetVideo("https://m.youtube.com/", out _, out _) ||
            TryGetVideo("https://evil.example/watch?v=dQw4w9WgXcQ", out _, out _) ||
            TryGetVideo("http://m.youtube.com/watch?v=dQw4w9WgXcQ", out _, out _) ||
            TryGetVideo("https://m.youtube.com/watch?v=../../x", out _, out _) ||
            BuildUrl("dQw4w9WgXcQ", false, true) != "https://m.youtube.com/watch?v=dQw4w9WgXcQ" ||
            WithPosition("https://m.youtube.com/watch?v=dQw4w9WgXcQ&t=10&list=PL1", 95) !=
                "https://m.youtube.com/watch?v=dQw4w9WgXcQ&list=PL1&t=95s" ||
            WithPosition("https://m.youtube.com/watch?v=dQw4w9WgXcQ", 2) != "https://m.youtube.com/watch?v=dQw4w9WgXcQ" ||
            WithPosition("https://m.youtube.com/", 95) != "https://m.youtube.com/" ||
            WithPosition("https://www.youtube.com/shorts/abcDEF12345", 95) != "https://www.youtube.com/shorts/abcDEF12345" ||
            IsYouTube("https://youtube.com.evil.example/watch?v=dQw4w9WgXcQ") ||
            CleanTitle("(3) Song name - YouTube") != "Song name" || CleanTitle("YouTube") != "")
            throw new InvalidOperationException("YouTube link parsing is broken.");
    }

    private static string QueryValue(string query, string key)
    {
        foreach (string part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            if (eq > 0 && part[..eq] == key)
                return Uri.UnescapeDataString(part[(eq + 1)..]);
        }
        return string.Empty;
    }
}
