namespace WorkChatMini;

internal enum LinkApp { None, Messenger, Facebook, YouTube, Discord, Zalo }

internal enum LinkClass
{
    Rejected,       // never acted on
    PageContent,    // about, blob or data
    ExternalScheme, // would need another program
    App,            // a page that belongs in one of the pinned apps
    SignIn,         // a sign-in, consent or payment step that stays with the page that started it
    FileHost,       // a download or media server, never an app page
    Web             // everything else
}

// Host is the host the link finally leads to: for a link wrapper, the wrapped address.
internal readonly record struct LinkTarget(LinkClass Class, LinkApp App, string Host);

internal enum LinkSurface { PinnedApp, WebTab, Companion }

internal enum LinkAction
{
    Proceed,        // leave the page and WebView2 to do what was asked
    Block,
    OpenHere,       // popup shown in the view that asked
    OpenInApp,
    OpenInWeb,
    OpenFile,       // popup to a file server: a Web tab appears only if a page does
    PopupTab,       // a Web tab that stays linked to its opener, as window.open expects
    ExternalScheme
}

internal readonly record struct LinkDecision(LinkAction Action, LinkApp Destination = LinkApp.None);

internal readonly record struct LinkRequest(
    LinkSurface Surface,
    LinkApp SurfaceApp,
    string? CurrentUrl,
    string? TargetUrl,
    bool Popup,
    bool UserInitiated,
    bool Redirected = false,
    bool SizedPopup = false);

/// <summary>
/// Decides which WorkChat surface a link belongs to. Pure rules on top of <see cref="PageUriPolicy"/>:
/// nothing here navigates, and nothing is ever handed to the Windows shell. Hosts are compared label
/// by label, so look-alike and suffix domains never match.
/// </summary>
internal static class LinkRouter
{
    private static readonly string[] SignInHosts =
    {
        "accounts.google.com", "accounts.youtube.com", "appleid.apple.com", "login.microsoftonline.com",
        "login.live.com", "id.zalo.me", "oauth.zaloapp.com", "paypal.com", "www.paypal.com",
        "checkout.stripe.com", "pay.google.com"
    };

    // First path segment on an app's own site that is a sign-in, consent or share dialog.
    private static readonly string[] SignInPaths =
    {
        "login", "login.php", "checkpoint", "two_step_verification", "two_factor", "dialog",
        "sharer", "sharer.php", "share.php", "signin", "register", "recover", "verify"
    };

    private static readonly string[] SignInSegments = { "oauth", "oauth2", "authorize", "saml", "saml2", "sso" };

    // Servers that hand out attachments and media for the apps.
    private static readonly string[] FileDomains =
    {
        "cdn.discordapp.com", "discordapp.net", "fbcdn.net", "fbsbx.com", "cdninstagram.com",
        "googlevideo.com", "ytimg.com", "zadn.vn", "zdn.vn"
    };

    // Pages of the browser itself, such as an installed extension's: no other program is involved.
    private static readonly string[] BrowserSchemes = { "chrome-extension", "extension", "edge", "chrome" };

    internal static LinkTarget Classify(string? url)
    {
        if (BrowserSchemes.Contains(SchemeOf(url), StringComparer.Ordinal))
            return new(LinkClass.PageContent, LinkApp.None, string.Empty);
        switch (PageUriPolicy.Classify(url))
        {
            case PageUriKind.Rejected: return new(LinkClass.Rejected, LinkApp.None, string.Empty);
            case PageUriKind.PageContent: return new(LinkClass.PageContent, LinkApp.None, string.Empty);
            case PageUriKind.ExternalApp: return new(LinkClass.ExternalScheme, LinkApp.None, string.Empty);
        }

        var uri = new Uri(url!, UriKind.Absolute);
        // A wrapper such as l.facebook.com/l.php?u=... is classified by where it leads. The caller
        // still opens the wrapper itself, so the site's own link check keeps running.
        if (TryGetWrappedAddress(uri, out Uri? wrapped))
            uri = wrapped!;
        return ClassifyWeb(uri);
    }

    internal static LinkDecision Decide(in LinkRequest request)
    {
        LinkTarget target = Classify(request.TargetUrl);
        return request.Popup ? DecidePopup(request, target) : DecideNavigation(request, target);
    }

    // A server redirect that continues a link the user opened in a Web tab.
    internal static LinkDecision DecideRedirect(string? startUrl, string? targetUrl)
    {
        LinkTarget start = Classify(startUrl), target = Classify(targetUrl);
        return start.Class == LinkClass.Web && target.Class == LinkClass.App && !InFamily(target.App, start.Host)
            ? new(LinkAction.OpenInApp, target.App)
            : new(LinkAction.Proceed);
    }

    private static LinkDecision DecidePopup(in LinkRequest request, LinkTarget target)
    {
        // WebView2 leaves popup blocking to the host: only popups the user asked for are opened.
        if (!request.UserInitiated || target.Class == LinkClass.Rejected)
            return new(LinkAction.Block);
        bool web = request.Surface == LinkSurface.WebTab;
        if (target.Class == LinkClass.ExternalScheme)
            return new(LinkAction.ExternalScheme);
        if (target.Class == LinkClass.PageContent)
            return new(web ? LinkAction.PopupTab : LinkAction.Block);
        if (request.SizedPopup || target.Class == LinkClass.SignIn)
            return new(LinkAction.PopupTab);
        if (target.Class == LinkClass.App)
        {
            if (!web && target.App == request.SurfaceApp)
                return new(LinkAction.OpenHere, target.App);
            if (web && InFamily(target.App, Classify(request.CurrentUrl).Host))
                return new(LinkAction.PopupTab);
            return new(LinkAction.OpenInApp, target.App);
        }
        if (web)
            return new(LinkAction.PopupTab);
        return new(target.Class == LinkClass.FileHost ? LinkAction.OpenFile : LinkAction.OpenInWeb);
    }

    // Same-window navigation of the top-level page. Only a link the user followed is ever moved;
    // redirects, scripts, history and host navigation stay where they are.
    private static LinkDecision DecideNavigation(in LinkRequest request, LinkTarget target)
    {
        if (target.Class == LinkClass.ExternalScheme)
            return new(LinkAction.ExternalScheme);
        if (!request.UserInitiated || request.Redirected || target.Class is not (LinkClass.App or LinkClass.Web))
            return new(LinkAction.Proceed);
        LinkTarget current = Classify(request.CurrentUrl);
        if (current.Class == LinkClass.SignIn)
            return new(LinkAction.Proceed);

        if (request.Surface == LinkSurface.WebTab)
        {
            return target.Class == LinkClass.App && current.Class is LinkClass.App or LinkClass.Web &&
                   !InFamily(target.App, current.Host)
                ? new(LinkAction.OpenInApp, target.App)
                : new(LinkAction.Proceed);
        }

        // An app view that is already away from its own site is in the middle of something.
        if (!InFamily(request.SurfaceApp, current.Host))
            return new(LinkAction.Proceed);
        if (target.Class == LinkClass.App)
        {
            return target.App == request.SurfaceApp
                ? new(LinkAction.Proceed)
                : new(LinkAction.OpenInApp, target.App);
        }
        return new(InFamily(request.SurfaceApp, target.Host) ? LinkAction.Proceed : LinkAction.OpenInWeb);
    }

    internal static bool InFamily(LinkApp app, string host) => app switch
    {
        LinkApp.Messenger => Under(host, "messenger.com"),
        LinkApp.Facebook => Under(host, "facebook.com") || Under(host, "fb.com"),
        LinkApp.YouTube => Under(host, "youtube.com") || host == "youtu.be",
        LinkApp.Discord => Under(host, "discord.com") || Under(host, "discordapp.com") && host != "cdn.discordapp.com",
        LinkApp.Zalo => Under(host, "zalo.me") || Under(host, "zaloapp.com"),
        _ => false
    };

    private static LinkTarget ClassifyWeb(Uri uri)
    {
        string host = NormalizeHost(uri);
        if (IsSignInStep(uri, host))
            return new(LinkClass.SignIn, LinkApp.None, host);
        if (FileDomains.Any(domain => Under(host, domain)))
            return new(LinkClass.FileHost, LinkApp.None, host);
        LinkApp app = AppPage(uri, host);
        return new(app == LinkApp.None ? LinkClass.Web : LinkClass.App, app, host);
    }

    private static LinkApp AppPage(Uri uri, string host)
    {
        if (IsWrapperHost(host))
            return LinkApp.None;
        if (Under(host, "messenger.com") || host == "m.me")
            return LinkApp.Messenger;
        if (Under(host, "facebook.com") || Under(host, "fb.com") || host is "fb.watch" or "fb.me")
            return LinkApp.Facebook;
        if (Under(host, "youtube.com") || host == "youtu.be")
            return LinkApp.YouTube;
        if (host is "discord.com" or "www.discord.com" or "ptb.discord.com" or "canary.discord.com" or
            "discord.gg" or "www.discord.gg" or "discordapp.com" or "www.discordapp.com")
            return LinkApp.Discord;
        if (host == "chat.zalo.me")
            return LinkApp.Zalo;
        if (host is "zalo.me" or "www.zalo.me")
        {
            // Group invitations and numeric contact links open a chat; the rest is a public website.
            string[] path = Segments(uri);
            if (path.Length >= 1 && (path[0] == "g" || path[0].All(char.IsAsciiDigit)))
                return LinkApp.Zalo;
        }
        return LinkApp.None;
    }

    private static bool IsSignInStep(Uri uri, string host)
    {
        if (SignInHosts.Contains(host))
            return true;
        string[] path = Segments(uri);
        if (path.Any(SignInSegments.Contains))
            return true;
        if (QueryValue(uri, "client_id") is not null && QueryValue(uri, "redirect_uri") is not null)
            return true;
        bool appSite = Enum.GetValues<LinkApp>().Any(app => InFamily(app, host));
        if (!appSite || path.Length == 0)
            return false;
        // "/v19.0/dialog/oauth" starts with a version number.
        int first = path.Length > 1 && path[0].Length > 1 && path[0][0] == 'v' && char.IsAsciiDigit(path[0][1]) ? 1 : 0;
        return SignInPaths.Contains(path[first]);
    }

    private static bool IsWrapperHost(string host) =>
        host is "l.facebook.com" or "lm.facebook.com" or "l.messenger.com";

    private static bool TryGetWrappedAddress(Uri uri, out Uri? wrapped)
    {
        wrapped = null;
        string host = NormalizeHost(uri);
        string? name = null;
        if (uri.AbsolutePath == "/l.php" && (Under(host, "facebook.com") || Under(host, "messenger.com")))
            name = "u";
        else if (uri.AbsolutePath == "/redirect" && Under(host, "youtube.com"))
            name = "q";
        if (name is null || QueryValue(uri, name) is not { } value || !PageUriPolicy.IsWeb(value))
            return false;
        wrapped = new Uri(value, UriKind.Absolute);
        return true;
    }

    /// <summary>
    /// The web address an app link itself names as its fallback. Only the documented Android
    /// "intent:" form is read; other schemes carry no address that can be converted without guessing.
    /// </summary>
    internal static bool TryGetWebFallback(string? link, out string fallback)
    {
        fallback = string.Empty;
        if (link is null || !link.StartsWith("intent:", StringComparison.OrdinalIgnoreCase) ||
            !link.EndsWith(";end", StringComparison.Ordinal))
            return false;
        int marker = link.IndexOf("#Intent;", StringComparison.Ordinal);
        if (marker < 0)
            return false;
        string[] fields = link[(marker + "#Intent;".Length)..].Split(';', StringSplitOptions.RemoveEmptyEntries);

        const string named = "S.browser_fallback_url=";
        string? candidate = fields.FirstOrDefault(field => field.StartsWith(named, StringComparison.Ordinal));
        if (candidate is not null)
            candidate = Uri.UnescapeDataString(candidate[named.Length..]);
        else if (fields.Contains("scheme=https") && link.StartsWith("intent://", StringComparison.OrdinalIgnoreCase))
            candidate = "https://" + link["intent://".Length..marker];

        if (candidate is null || !candidate.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            !PageUriPolicy.IsWeb(candidate))
            return false;
        fallback = candidate;
        return true;
    }

    // The two schemes a user may still confirm in WebView2's own dialog.
    internal static bool IsConfirmableScheme(string? link) => SchemeOf(link) is "mailto" or "tel";

    internal static string SchemeOf(string? link) =>
        Uri.TryCreate(link, UriKind.Absolute, out Uri? uri) ? uri.Scheme : "(unreadable)";

    private static string NormalizeHost(Uri uri) => uri.IdnHost.TrimEnd('.').ToLowerInvariant();

    private static bool Under(string host, string domain) =>
        host == domain || host.Length > domain.Length && host[host.Length - domain.Length - 1] == '.' &&
        host.EndsWith(domain, StringComparison.Ordinal);

    private static string[] Segments(Uri uri) =>
        uri.AbsolutePath.ToLowerInvariant().Split('/', StringSplitOptions.RemoveEmptyEntries);

    private static string? QueryValue(Uri uri, string name)
    {
        foreach (string part in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int equals = part.IndexOf('=');
            if (equals > 0 && part.AsSpan(0, equals).SequenceEqual(name))
                return Uri.UnescapeDataString(part[(equals + 1)..]);
        }
        return null;
    }
}
