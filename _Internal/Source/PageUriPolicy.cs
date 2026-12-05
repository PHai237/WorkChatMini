namespace WorkChatMini;

internal enum PageUriKind
{
    Rejected,     // empty, malformed, relative, local file or script: never acted on
    Web,          // absolute http/https with a host
    PageContent,  // about/blob/data: only meaningful inside a Web tab
    ExternalApp   // any other well-formed scheme
}

/// <summary>
/// The shared rules for URIs supplied by web pages. Nothing classified here is ever handed to
/// the Windows shell by WorkChat.
/// </summary>
internal static class PageUriPolicy
{
    internal static PageUriKind Classify(string? value)
    {
        if (string.IsNullOrEmpty(value) || HasUnsafeCharacters(value) ||
            !Uri.TryCreate(value, UriKind.Absolute, out Uri? uri))
            return PageUriKind.Rejected;

        // .NET also reads drive letters, UNC paths and "//host" as absolute file URIs, so the
        // parsed scheme must be the one actually written.
        string scheme = uri.Scheme;
        if (value.Length <= scheme.Length || value[scheme.Length] != ':' ||
            !value.AsSpan(0, scheme.Length).Equals(scheme, StringComparison.OrdinalIgnoreCase))
            return PageUriKind.Rejected;

        if (scheme == Uri.UriSchemeHttp || scheme == Uri.UriSchemeHttps)
        {
            bool hasAuthority = value.AsSpan(scheme.Length).StartsWith("://", StringComparison.Ordinal);
            return hasAuthority && uri.Host.Length > 0 ? PageUriKind.Web : PageUriKind.Rejected;
        }

        return scheme switch
        {
            "file" or "javascript" or "vbscript" => PageUriKind.Rejected,
            "about" or "blob" or "data" => PageUriKind.PageContent,
            _ => PageUriKind.ExternalApp
        };
    }

    internal static bool IsWeb(string? value) => Classify(value) == PageUriKind.Web;

    // Web tabs only. An app link goes back into the same WebView2, whose own confirmation decides
    // whether another application opens. Everything else is never passed on.
    internal static bool TryHandToWebView2(string? value, Action<string> navigateSourceTab)
    {
        if (value is null || Classify(value) != PageUriKind.ExternalApp)
            return false;
        navigateSourceTab(value);
        return true;
    }

    private static bool HasUnsafeCharacters(string value) =>
        char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]) || value.Any(char.IsControl);
}
