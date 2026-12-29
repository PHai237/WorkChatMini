using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace WorkChatMini;

// Link routing. Every https address is answered from memory by the fixture below, so no case reaches
// the internet or an account, and no custom scheme used here is one Tapple may hand to Windows.
public partial class MainWindow
{
    private readonly List<(CoreWebView2 Core, string Uri, bool Cancelled)> _fixtureNavigations = new();
    private readonly List<(string Uri, bool Cancelled)> _fixtureLaunches = new();
    private readonly List<(string Uri, bool Cancelled)> _fixtureFrames = new();

    private static readonly MiniSite[] SelfTestApps =
        { MiniSite.Messenger, MiniSite.Facebook, MiniSite.YouTube, MiniSite.Discord, MiniSite.Zalo };

    private IEnumerable<SelfTestCase> LinkCases() => new SelfTestCase[]
    {
        new("links.rules", true, () => { VerifyLinkMatrix(); VerifyLinkSafetyRules(); return Task.CompletedTask; }),
        new("links.app-popups", true, VerifyAppPopupRoutingSelfTest),
        new("links.same-window", true, VerifySameWindowRoutingSelfTest, 40),
        new("links.web-tabs", false, VerifyWebTabRoutingSelfTest, 40),
        new("links.custom-schemes", true, VerifyCustomSchemeSelfTest, 40),
        new("links.sign-in-popup", false, VerifySignInPopupSelfTest),
        new("links.tab-limit", false, VerifyLinkTabLimitSelfTest, 40),
        new("links.call-protection", true, VerifyLinkCallProtectionSelfTest),
        new("links.companion", false, VerifyCompanionLinkSelfTest),
        new("links.viewable-file", false, VerifyViewableFileLinkSelfTest)
    };

    // ------------------------------------------------------------------ pure rules

    private void VerifyLinkMatrix()
    {
        (string Url, LinkApp App)[] destinations =
        {
            ("https://www.messenger.com/t/1", LinkApp.Messenger), ("https://m.me/probe", LinkApp.Messenger),
            ("https://www.facebook.com/groups/1", LinkApp.Facebook), ("https://fb.watch/probe", LinkApp.Facebook),
            ("https://www.youtube.com/watch?v=probe", LinkApp.YouTube), ("https://youtu.be/probe", LinkApp.YouTube),
            ("https://discord.com/channels/1/2", LinkApp.Discord), ("https://discord.gg/probe", LinkApp.Discord),
            ("https://chat.zalo.me/", LinkApp.Zalo), ("https://zalo.me/g/probe", LinkApp.Zalo),
            ("https://example.test/page", LinkApp.None), ("https://shopee.vn/item", LinkApp.None),
            ("https://s.shopee.vn/probe", LinkApp.None), ("https://www.tiktok.com/@probe", LinkApp.None),
            ("https://vt.tiktok.com/probe", LinkApp.None), ("https://zalo.me/pc", LinkApp.None)
        };
        var sources = new List<(LinkSurface Surface, LinkApp App, string Page)>();
        foreach (MiniSite site in SelfTestApps)
        {
            sources.Add((LinkSurface.PinnedApp, AppOf(site), GetSiteHomeUrl(site)));
            sources.Add((LinkSurface.Companion, AppOf(site), GetSiteHomeUrl(site)));
            sources.Add((LinkSurface.WebTab, LinkApp.None, GetSiteHomeUrl(site)));
        }
        sources.Add((LinkSurface.WebTab, LinkApp.None, "https://search.example.test/results"));

        int checkedRoutes = 0;
        foreach ((LinkSurface surface, LinkApp sourceApp, string page) in sources)
        {
            LinkApp pageApp = LinkRouter.Classify(page).App;
            foreach ((string url, LinkApp app) in destinations)
            {
                bool web = surface == LinkSurface.WebTab;
                LinkDecision popup = LinkRouter.Decide(new LinkRequest(surface, sourceApp, page, url, true, true));
                LinkDecision expectedPopup =
                    web ? app == LinkApp.None || app == pageApp ? new(LinkAction.PopupTab) : new(LinkAction.OpenInApp, app)
                    : app == LinkApp.None ? new(LinkAction.OpenInWeb)
                    : app == sourceApp ? new(LinkAction.OpenHere, app) : new(LinkAction.OpenInApp, app);
                Require(popup == expectedPopup, $"Popup {surface}/{sourceApp} on {page} to {url}: {popup.Action}/{popup.Destination}.");

                LinkDecision follow = LinkRouter.Decide(new LinkRequest(surface, sourceApp, page, url, false, true));
                LinkDecision expectedFollow =
                    web ? app == LinkApp.None || app == pageApp ? new(LinkAction.Proceed) : new(LinkAction.OpenInApp, app)
                    : app == sourceApp || sourceApp == LinkApp.Zalo && url.Contains("zalo.me/") ? new(LinkAction.Proceed)
                    : app == LinkApp.None ? new(LinkAction.OpenInWeb) : new(LinkAction.OpenInApp, app);
                Require(follow == expectedFollow, $"Link {surface}/{sourceApp} on {page} to {url}: {follow.Action}/{follow.Destination}.");

                // What the user did not do is never moved.
                Require(LinkRouter.Decide(new LinkRequest(surface, sourceApp, page, url, false, false)).Action == LinkAction.Proceed &&
                    LinkRouter.Decide(new LinkRequest(surface, sourceApp, page, url, false, true, Redirected: true)).Action == LinkAction.Proceed &&
                    LinkRouter.Decide(new LinkRequest(surface, sourceApp, page, url, true, false)).Action == LinkAction.Block,
                    $"A script, redirect or automatic popup was acted on: {surface} to {url}.");
                checkedRoutes++;
            }
        }
        SelfTestNote($"routes={checkedRoutes}");
    }

    private static void VerifyLinkSafetyRules()
    {
        void Expect(string url, LinkClass kind, LinkApp app = LinkApp.None)
        {
            LinkTarget target = LinkRouter.Classify(url);
            Require(target.Class == kind && target.App == app, $"{url} classified as {target.Class}/{target.App}.");
        }
        foreach (string spoof in new[]
        {
            "https://facebook.com.evil.test/", "https://evilfacebook.com/", "https://discord.com.evil.test/",
            "https://discord-com.test/", "https://youtube.com@evil.test/", "https://evil.test/?u=https://discord.com/",
            "https://evil.test/https://www.messenger.com/", "https://f\u0430cebook.com/", "https://zalo.me.evil.test/g/1",
            "https://evil.test/l.php?u=https%3A%2F%2Fdiscord.com%2F"
        })
            Expect(spoof, LinkClass.Web);
        foreach (string file in new[]
        {
            "https://cdn.discordapp.com/attachments/1/2/a.zip", "https://media.discordapp.net/attachments/1/2/a.png",
            "https://scontent.xx.fbcdn.net/v/a.jpg", "https://cdn.fbsbx.com/v/a.pdf", "https://f1.zdn.vn/a",
            "https://rr1.googlevideo.com/videoplayback"
        })
            Expect(file, LinkClass.FileHost);
        foreach (string step in new[]
        {
            "https://accounts.google.com/o/oauth2/v2/auth", "https://www.facebook.com/v19.0/dialog/oauth?client_id=1",
            "https://m.facebook.com/login.php?next=x", "https://www.facebook.com/sharer/sharer.php?u=x",
            "https://discord.com/oauth2/authorize?client_id=1", "https://discord.com/login",
            "https://id.zalo.me/account", "https://sso.example.test/saml/login",
            "https://example.test/connect?client_id=1&redirect_uri=https%3A%2F%2Fapp.test"
        })
            Expect(step, LinkClass.SignIn);
        // Share links are content, and a wrapper is judged by where it leads.
        Expect("https://www.facebook.com/share/p/probe", LinkClass.App, LinkApp.Facebook);
        Expect("https://l.facebook.com/l.php?u=https%3A%2F%2Fwww.youtube.com%2Fwatch%3Fv%3Dx&h=1", LinkClass.App, LinkApp.YouTube);
        Expect("https://l.messenger.com/l.php?u=https%3A%2F%2Fshopee.vn%2Fa", LinkClass.Web);
        Expect("https://lm.facebook.com/l.php", LinkClass.Web);
        Expect("https://www.youtube.com/redirect?q=https%3A%2F%2Fdiscord.gg%2Fx", LinkClass.App, LinkApp.Discord);
        Expect("https://l.facebook.com/l.php?u=javascript%3Aalert(1)", LinkClass.Web);
        Expect("shopeevn://home", LinkClass.ExternalScheme);
        Expect("snssdk1233://user", LinkClass.ExternalScheme);
        Expect("file:///C:/probe", LinkClass.Rejected);
        // An extension's own page is the browser's business, not another program.
        Expect("chrome-extension://abcdefgh/blocked.html", LinkClass.PageContent);
        Require(LinkRouter.Decide(new LinkRequest(LinkSurface.WebTab, LinkApp.None, "https://example.test/",
                "chrome-extension://abcdefgh/blocked.html", false, false)).Action == LinkAction.Proceed,
            "An extension page would be treated as another program.");

        void Fallback(string link, string? expected) => Require(
            LinkRouter.TryGetWebFallback(link, out string url) == (expected is not null) && url == (expected ?? string.Empty),
            $"Web fallback of {link} was '{url}'.");
        Fallback("intent://x#Intent;scheme=tk;S.browser_fallback_url=https%3A%2F%2Fshop.example.test%2Fi%3Fid%3D7%26a%3Db;end",
            "https://shop.example.test/i?id=7&a=b");
        Fallback("intent://shop.example.test/i?id=7#Intent;scheme=https;package=test.app;end", "https://shop.example.test/i?id=7");
        Fallback("intent://x#Intent;scheme=tk;S.browser_fallback_url=http%3A%2F%2Fshop.example.test%2F;end", null);
        Fallback("intent://x#Intent;scheme=tk;S.browser_fallback_url=javascript%3Aalert(1);end", null);
        Fallback("intent://x#Intent;scheme=tk;package=test.app;end", null);
        Fallback("intent://shop.example.test/i#Intent;scheme=https", null);
        Fallback("shopeevn://home?url=https%3A%2F%2Fshopee.vn", null);
        Fallback("tiktok://user/profile", null);

        Require(LinkRouter.DecideRedirect("https://short.example.test/a", "https://youtu.be/x").Action == LinkAction.OpenInApp &&
            LinkRouter.DecideRedirect("https://short.example.test/a", "https://example.test/").Action == LinkAction.Proceed &&
            LinkRouter.DecideRedirect("https://accounts.google.com/o/oauth2/auth", "https://www.youtube.com/").Action == LinkAction.Proceed &&
            LinkRouter.DecideRedirect("https://short.example.test/a", "https://discord.com/oauth2/authorize").Action == LinkAction.Proceed &&
            LinkRouter.DecideRedirect("https://www.youtube.com/a", "https://m.youtube.com/b").Action == LinkAction.Proceed,
            "A redirect rule changed.");
        // A view already away from its own site, or on a sign-in page, is left to finish.
        Require(LinkRouter.Decide(new LinkRequest(LinkSurface.PinnedApp, LinkApp.Discord, "https://example.test/step",
                "https://other.test/", false, true)).Action == LinkAction.Proceed &&
            LinkRouter.Decide(new LinkRequest(LinkSurface.PinnedApp, LinkApp.Facebook, "https://m.facebook.com/login/",
                "https://partner.example.test/", false, true)).Action == LinkAction.Proceed &&
            LinkRouter.Decide(new LinkRequest(LinkSurface.PinnedApp, LinkApp.Zalo, "https://chat.zalo.me/",
                "https://id.zalo.me/account", false, true)).Action == LinkAction.Proceed,
            "A sign-in flow would be pulled out of its view.");
    }

    // ------------------------------------------------------------------ fixtures

    private void ServeLinkFixtures(CoreWebView2 core)
    {
        core.Profile.DefaultDownloadFolderPath = Path.Combine(AppRuntime.DataDirectory, "Downloads");
        core.AddWebResourceRequestedFilter("https://*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            var uri = new Uri(e.Request.Uri);
            if (uri.AbsolutePath.EndsWith("/wcm-server-error", StringComparison.Ordinal))
            {
                // An empty error reply makes the browser show its own error page.
                e.Response = _webEnvironment!.CreateWebResourceResponse(null, 500, "Server Error", string.Empty);
                return;
            }
            if (uri.AbsolutePath.EndsWith("/wcm-picture.png", StringComparison.Ordinal))
            {
                // A file server answering with something meant to be looked at, not saved.
                e.Response = _webEnvironment!.CreateWebResourceResponse(new MemoryStream(Convert.FromBase64String(
                    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhWWOkQAAAABJRU5ErkJggg==")),
                    200, "OK", "Content-Type: image/png");
                return;
            }
            bool attachment = uri.AbsolutePath.Contains("/attachments/", StringComparison.Ordinal);
            string script = uri.AbsolutePath.EndsWith("/wcm-auto", StringComparison.Ordinal)
                ? "<script>setTimeout(()=>location.href='https://shop.example.test/by-script',150)</script>"
                : string.Empty;
            byte[] body = Encoding.UTF8.GetBytes(attachment
                ? "fixture file"
                : $"<!doctype html><meta charset=utf-8><title>WCM {uri.Host}{uri.AbsolutePath}</title><p>fixture{script}");
            string headers = attachment
                ? "Content-Type: application/octet-stream\r\nContent-Disposition: attachment; filename=\"wcm-fixture.bin\""
                : "Content-Type: text/html; charset=utf-8";
            e.Response = _webEnvironment!.CreateWebResourceResponse(new MemoryStream(body), 200, "OK", headers);
        };
        core.NavigationStarting += (_, e) => _fixtureNavigations.Add((core, e.Uri, e.Cancel));
        core.FrameNavigationStarting += (_, e) => _fixtureFrames.Add((e.Uri, e.Cancel));
        core.LaunchingExternalUriScheme += (_, e) => _fixtureLaunches.Add((e.Uri, e.Cancel));
    }

    private void UseLinkFixtures()
    {
        _fixtureNavigations.Clear();
        _fixtureLaunches.Clear();
        _fixtureFrames.Clear();
        _selfTestCoreSetup = ServeLinkFixtures;
    }

    // Returns app views and link state to "never opened", so cases stay independent.
    private void ResetSelfTestLinkState()
    {
        _selfTestCoreSetup = null;
        _initialSiteUrls.Clear();
        _lastLinkFallback = default;
        _lastBlockedLinkNotice = default;
        HideNotice();
        foreach (MiniSite site in SelfTestApps)
        {
            WebView2 old = GetWebView(site);
            if (old.CoreWebView2 is null && !IsSiteInitialized(site))
                continue;
            DetachConfiguredWebView(old);
            int index = WebViewHostGrid.Children.IndexOf(old);
            WebView2 fresh = CreateReplacementWebView();
            WebViewHostGrid.Children.RemoveAt(index);
            WebViewHostGrid.Children.Insert(index, fresh);
            switch (site)
            {
                case MiniSite.Messenger: MessengerWebView = fresh; _messengerInitialized = false; break;
                case MiniSite.Facebook: FacebookWebView = fresh; _facebookInitialized = false; break;
                case MiniSite.YouTube: YouTubeWebView = fresh; _youtubeInitialized = false; break;
                case MiniSite.Discord: DiscordWebView = fresh; _discordInitialized = false; break;
                default: ZaloWebView = fresh; _zaloInitialized = false; break;
            }
            old.Dispose();
            _recoveryEpoch[site]++;
            _recoveryAttempts[site] = 0;
            _recoveryScheduledSites.Remove(site);
        }
    }

    private static Task RunAsUserAsync(CoreWebView2 core, string script) =>
        core.CallDevToolsProtocolMethodAsync("Runtime.evaluate",
            JsonSerializer.Serialize(new { expression = script + "; 0", userGesture = true }));

    private static Task ClickLinkAsync(CoreWebView2 core, string url) => RunAsUserAsync(core,
        $"{{const a=document.createElement('a');a.href={JsonSerializer.Serialize(url)};document.body.appendChild(a);a.click();}}");

    private static Task OpenWindowAsync(CoreWebView2 core, string url, string features = "") => RunAsUserAsync(core,
        $"window.open({JsonSerializer.Serialize(url)},'_blank',{JsonSerializer.Serialize(features)})");

    private static async Task MarkPageAsync(CoreWebView2 core) => await core.ExecuteScriptAsync("window.wcmMarker=1");

    private static async Task RequireUntouchedAsync(CoreWebView2 core, string url, string who) =>
        Require(core.Source == url && await core.ExecuteScriptAsync("window.wcmMarker||0") == "1",
            $"{who} was navigated or reloaded (now {SafeHost(core.Source)}).");

    private async Task<CoreWebView2> OpenFixtureAppAsync(MiniSite site)
    {
        await SwitchToSiteAsync(site);
        await WaitUntilAsync(() => GetWebView(site).CoreWebView2?.DocumentTitle.StartsWith("WCM ", StringComparison.Ordinal) == true &&
            _siteHealth[site].State == "Ready", $"the {site} fixture");
        CoreWebView2 core = GetWebView(site).CoreWebView2;
        await MarkPageAsync(core);
        return core;
    }

    private Task WaitForAppPageAsync(MiniSite site, string titleStart) => WaitUntilAsync(() =>
        _activeSite == site && GetWebView(site).CoreWebView2?.DocumentTitle.StartsWith(titleStart, StringComparison.Ordinal) == true,
        $"{site} to show '{titleStart}'");

    private Task<BrowserTabState> WaitForTabAsync(string titleStart) => WaitForValueAsync(() =>
        _activeSite == MiniSite.Web && _activeBrowserTab is { Initialized: true } tab &&
        tab.WebView.CoreWebView2?.DocumentTitle.StartsWith(titleStart, StringComparison.Ordinal) == true &&
        !tab.NavigationInProgress ? tab : null, $"a Web tab showing '{titleStart}'");

    private static async Task<T> WaitForValueAsync<T>(Func<T?> read, string what) where T : class
    {
        T? value = null;
        await WaitUntilAsync(() => (value = read()) is not null, what);
        return value!;
    }

    private int NavigationsOf(CoreWebView2 core) => _fixtureNavigations.Count(item => ReferenceEquals(item.Core, core));

    // The page's title can arrive a moment before the browser reports the load as complete, so a load
    // still running is waited for. A failed or repeated load is not: that is what this looks for.
    private async Task RequireHealthyAsync(MiniSite site)
    {
        await WaitUntilAsync(() => _siteHealth[site].State != "Loading", $"{site} to finish loading");
        Require(_siteHealth[site].State == "Ready" && _recoveryAttempts[site] == 0 && !_recoveryScheduledSites.Contains(site),
            $"{site} was treated as failed: {_siteHealth[site].State} {_siteHealth[site].Error}.");
    }

    // ------------------------------------------------------------------ real views

    private async Task VerifyAppPopupRoutingSelfTest()
    {
        UseLinkFixtures();
        CoreWebView2 discord = await OpenFixtureAppAsync(MiniSite.Discord);
        string home = discord.Source;
        int discordNavigations = NavigationsOf(discord);

        await OpenWindowAsync(discord, "https://www.youtube.com/watch?v=wcmfirst");
        await WaitForAppPageAsync(MiniSite.YouTube, "WCM www.youtube.com/watch");
        CoreWebView2 youtube = YouTubeWebView.CoreWebView2;
        WebView2 youtubeView = YouTubeWebView;
        Require(NavigationsOf(youtube) == 1, "A new app view must load the link as its only page.");

        await SwitchToSiteAsync(MiniSite.Discord);
        await OpenWindowAsync(discord, "https://youtu.be/wcmsecond");
        await WaitForAppPageAsync(MiniSite.YouTube, "WCM youtu.be/wcmsecond");
        Require(ReferenceEquals(YouTubeWebView, youtubeView) && NavigationsOf(youtube) == 2, "The app view was not reused.");

        await RequireUntouchedAsync(discord, home, "The source app");
        Require(NavigationsOf(discord) == discordNavigations && _browserTabs.Count == 0, "Routing used the source view or a Web tab.");
        Require(!IsSiteInitialized(MiniSite.Facebook) && !IsSiteInitialized(MiniSite.Zalo), "An unrelated app was created.");

        // A popup within the same app stays in that app.
        await SwitchToSiteAsync(MiniSite.Discord);
        await OpenWindowAsync(discord, "https://discord.com/channels/1/2");
        await WaitForAppPageAsync(MiniSite.Discord, "WCM discord.com/channels/1/2");
        await RequireHealthyAsync(MiniSite.Discord);
    }

    // A file server is not proof of a download: a picture opened from an app is shown, not saved.
    private async Task VerifyViewableFileLinkSelfTest()
    {
        UseLinkFixtures();
        CoreWebView2 discord = await OpenFixtureAppAsync(MiniSite.Discord);
        string home = discord.Source;
        const string picture = "https://media.discordapp.net/wcm-picture.png";
        await OpenWindowAsync(discord, picture);
        await WaitUntilAsync(() => _activeSite == MiniSite.Web &&
            _activeBrowserTab is { Initialized: true, NavigationInProgress: false } tab &&
            tab.WebView.CoreWebView2?.Source == picture, "the picture to be shown in a Web tab");
        Require(_downloads.Count == 0 && _downloadHistory.Count == 0 && DownloadBar.Visibility != Visibility.Visible,
            "A picture was treated as a download.");
        await RequireUntouchedAsync(discord, home, "Discord after a picture");
    }

    private async Task VerifySameWindowRoutingSelfTest()
    {
        UseLinkFixtures();
        CoreWebView2 facebook = await OpenFixtureAppAsync(MiniSite.Facebook);
        string home = facebook.Source;

        // The wrapper itself is opened, so the site's own link check still runs.
        const string wrapper = "https://l.facebook.com/l.php?u=https%3A%2F%2Fshop.example.test%2Fitem%3Fid%3D7&h=probe";
        await ClickLinkAsync(facebook, wrapper);
        BrowserTabState tab = await WaitForTabAsync("WCM l.facebook.com/l.php");
        Require(tab.WebView.Source.AbsoluteUri == wrapper, "The link address was rewritten.");
        await RequireUntouchedAsync(facebook, home, "Facebook");
        await RequireHealthyAsync(MiniSite.Facebook);

        await SwitchToSiteAsync(MiniSite.Facebook);
        await ClickLinkAsync(facebook, "https://www.youtube.com/watch?v=wcmclick");
        await WaitForAppPageAsync(MiniSite.YouTube, "WCM www.youtube.com/watch");
        await RequireUntouchedAsync(facebook, home, "Facebook");
        await RequireHealthyAsync(MiniSite.Facebook);

        // Sign-in and the app's own pages stay in the view.
        await SwitchToSiteAsync(MiniSite.Facebook);
        await ClickLinkAsync(facebook, "https://m.facebook.com/groups/wcm");
        await WaitForAppPageAsync(MiniSite.Facebook, "WCM m.facebook.com/groups/wcm");
        await ClickLinkAsync(facebook, "https://accounts.google.com/o/oauth2/auth?client_id=0");
        await WaitForAppPageAsync(MiniSite.Facebook, "WCM accounts.google.com");
        Require(_browserTabs.Count == 1, "A same-app or sign-in link opened another tab.");

        // A page moving itself, with nothing the user did, stays in its view.
        facebook.Navigate("https://m.facebook.com/wcm-auto");
        await WaitForAppPageAsync(MiniSite.Facebook, "WCM shop.example.test/by-script");
        Require(_browserTabs.Count == 1, "A page's own script navigation was moved to a Web tab.");
    }

    private async Task VerifyWebTabRoutingSelfTest()
    {
        UseLinkFixtures();
        BrowserTabState tab = (await OpenSelfTestTabsAsync(1, load: true))[0];
        CoreWebView2 core = tab.WebView.CoreWebView2;
        string page = core.Source;
        await MarkPageAsync(core);

        await ClickLinkAsync(core, "https://www.youtube.com/watch?v=wcmweb");
        await WaitForAppPageAsync(MiniSite.YouTube, "WCM www.youtube.com/watch");
        await RequireUntouchedAsync(core, page, "The Web tab");
        Require(tab.Url == page && !tab.NavigationInProgress, "The tab lost its address.");

        // A redirect that continues the user's link reaches the app as well.
        await SwitchToSiteAsync(MiniSite.Web);
        await ClickLinkAsync(core, _selfTestServer!.Url("redirect?to=" + Uri.EscapeDataString("https://m.facebook.com/wcmredirect")));
        await WaitForAppPageAsync(MiniSite.Facebook, "WCM m.facebook.com/wcmredirect");
        await RequireUntouchedAsync(core, page, "The Web tab after a redirect");

        // The address bar is the user browsing in this tab: it stays here.
        await SwitchToSiteAsync(MiniSite.Web);
        int youtubeNavigations = NavigationsOf(YouTubeWebView.CoreWebView2);
        await NavigateActiveBrowserTabAsync("https://www.youtube.com/typed");
        await WaitForTabAsync("WCM www.youtube.com/typed");
        Require(NavigationsOf(YouTubeWebView.CoreWebView2) == youtubeNavigations, "A typed address was moved to the app.");
    }

    private async Task VerifyCustomSchemeSelfTest()
    {
        UseLinkFixtures();
        BrowserTabState tab = (await OpenSelfTestTabsAsync(1, load: true))[0];
        CoreWebView2 core = tab.WebView.CoreWebView2;
        string page = core.Source;
        await MarkPageAsync(core);

        foreach (string link in new[] { "wcm-selftest-app://open", "wcm-selftest-tk://user/profile" })
        {
            HideNotice();
            await ClickLinkAsync(core, link);
            await WaitUntilAsync(() => NoticeBar.Visibility == Visibility.Visible, "a notice about the blocked link");
            await RequireUntouchedAsync(core, page, "The page asking for another app");
            Require(tab.Url == page, "A custom scheme became the tab address.");
        }
        HideNotice();
        await OpenWindowAsync(core, "wcm-selftest-app://popup");
        await WaitUntilAsync(() => NoticeBar.Visibility == Visibility.Visible, "a notice about the blocked popup");
        Require(_fixtureLaunches.Count == 0 && _browserTabs.Count == 2, "A custom scheme reached the external launch step.");

        // A frame never raises a top-level navigation; it is stopped at its own.
        HideNotice();
        await RunAsUserAsync(core, "{const f=document.createElement('iframe');f.src='wcm-selftest-frame://open';document.body.appendChild(f);}");
        await WaitUntilAsync(() => NoticeBar.Visibility == Visibility.Visible, "a notice about the frame's request");
        Require(_fixtureFrames.Count(item => item.Uri.StartsWith("wcm-selftest-frame:", StringComparison.Ordinal)) > 0 &&
            _fixtureFrames.All(item => item.Cancelled == item.Uri.StartsWith("wcm-selftest-frame:", StringComparison.Ordinal)) &&
            _fixtureLaunches.All(launch => launch.Cancelled), "A frame could start another program.");
        await RequireUntouchedAsync(core, page, "The page with the frame");

        CoreWebView2 discord = await OpenFixtureAppAsync(MiniSite.Discord);
        string home = discord.Source;
        _fixtureLaunches.Clear();
        HideNotice();
        await ClickLinkAsync(discord, "wcm-selftest-app://from-app");
        await WaitUntilAsync(() => NoticeBar.Visibility == Visibility.Visible, "a notice in the app view");
        await RequireUntouchedAsync(discord, home, "Discord");
        await RequireHealthyAsync(MiniSite.Discord);
        Require(_fixtureLaunches.Count == 0, "An app view reached the external launch step.");

        // The only fallback used is the one an intent link names itself, and it cannot loop.
        await SwitchToSiteAsync(MiniSite.Web);
        const string intent = "intent://x#Intent;scheme=wcm-selftest-app;S.browser_fallback_url=https%3A%2F%2Fshop.example.test%2Ffallback%3Fid%3D7;end";
        await ClickLinkAsync(core, intent);
        BrowserTabState shown = await WaitForTabAsync("WCM shop.example.test/fallback");
        Require(shown == tab && core.Source == "https://shop.example.test/fallback?id=7", "The fallback lost its parameters or tab.");
        await MarkPageAsync(core);
        int navigations = NavigationsOf(core);
        HideNotice();
        await ClickLinkAsync(core, intent);
        await WaitUntilAsync(() => NoticeBar.Visibility == Visibility.Visible, "a notice instead of a loop");
        await RequireUntouchedAsync(core, "https://shop.example.test/fallback?id=7", "The fallback page");
        Require(NavigationsOf(core) == navigations + 1 && _fixtureLaunches.Count == 0, "The app link was followed twice.");
    }

    private async Task VerifySignInPopupSelfTest()
    {
        UseLinkFixtures();
        CoreWebView2 discord = await OpenFixtureAppAsync(MiniSite.Discord);
        string home = discord.Source;
        await OpenWindowAsync(discord, "https://accounts.google.com/o/oauth2/auth?client_id=0", "width=500,height=600");
        BrowserTabState popup = await WaitForTabAsync("WCM accounts.google.com");
        Require(await popup.WebView.CoreWebView2.ExecuteScriptAsync("!!window.opener") == "true",
            "The sign-in window lost the page that opened it.");
        Require(!IsSiteInitialized(MiniSite.YouTube) && !IsSiteInitialized(MiniSite.Facebook), "Sign-in was routed to an app.");

        await popup.WebView.CoreWebView2.ExecuteScriptAsync("window.close()");
        await WaitUntilAsync(() => !_browserTabs.Contains(popup) && _activeSite == MiniSite.Discord, "the sign-in window to close");
        await RequireUntouchedAsync(discord, home, "Discord after signing in");
        Require(_recentlyClosedBrowserTabs.Count == 0, "A sign-in window entered the reopen list.");
    }

    private async Task VerifyLinkTabLimitSelfTest()
    {
        UseLinkFixtures();
        // Saved tabs that were never loaded must survive a link opened from an app.
        _settings.BrowserTabUrls = new List<string> { "https://saved.example.test/one", "https://saved.example.test/two" };
        _settings.BrowserTabPinned = new List<bool> { true, false };
        _settings.BrowserActiveTabIndex = 0;
        CoreWebView2 discord = await OpenFixtureAppAsync(MiniSite.Discord);
        await OpenWindowAsync(discord, "https://shop.example.test/new");
        BrowserTabState added = await WaitForTabAsync("WCM shop.example.test/new");
        Require(_browserTabs.Count == 3 && _browserTabs[0].Url.EndsWith("/one", StringComparison.Ordinal) && _browserTabs[0].Pinned &&
            _browserTabs.Count(item => item.Initialized) == 1, "Saved tabs were replaced or loaded.");

        while (_browserTabs.Count < MaxBrowserTabs)
            await AddBrowserTabAsync($"https://saved.example.test/{_browserTabs.Count}", activate: false);
        string[] before = _browserTabs.Select(item => item.Url).ToArray();
        await SwitchToSiteAsync(MiniSite.Discord);
        HideNotice();
        await OpenWindowAsync(discord, "https://shop.example.test/sixth");
        await WaitUntilAsync(() => NoticeBar.Visibility == Visibility.Visible, "the tab limit notice");
        Require(_browserTabs.Select(item => item.Url).SequenceEqual(before) && NoticeActionButton.Visibility == Visibility.Visible,
            "A tab was replaced without being asked, or no choice was offered.");
        NoticeActionButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        await WaitForTabAsync("WCM shop.example.test/sixth");
        Require(_browserTabs.Count == MaxBrowserTabs, "The chosen action changed the tab count.");
    }

    private async Task VerifyLinkCallProtectionSelfTest()
    {
        UseLinkFixtures();
        CoreWebView2 discord = await OpenFixtureAppAsync(MiniSite.Discord);
        string home = discord.Source;
        CoreWebView2 facebook = await OpenFixtureAppAsync(MiniSite.Facebook);
        bool active = _discordCallActive;
        DateTimeOffset until = _discordCallProtectionUntilUtc;
        try
        {
            _discordCallActive = true;
            _discordCallProtectionUntilUtc = DateTimeOffset.MaxValue;
            HideNotice();
            await OpenWindowAsync(facebook, "https://discord.com/channels/9/9");
            await WaitUntilAsync(() => NoticeBar.Visibility == Visibility.Visible, "the call notice");
            await RequireUntouchedAsync(discord, home, "Discord during a call");
            Require(NoticeActionButton.Visibility == Visibility.Visible, "No other way to open the link was offered.");
            // The offered Web tab keeps the link: it is not sent back to the protected view.
            NoticeActionButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await WaitForTabAsync("WCM discord.com/channels/9/9");
            await RequireUntouchedAsync(discord, home, "Discord after choosing the Web tab");
        }
        finally
        {
            _discordCallActive = active;
            _discordCallProtectionUntilUtc = until;
        }
    }

    private async Task VerifyCompanionLinkSelfTest()
    {
        UseLinkFixtures();
        WorkChatCompanionWindow companion = CreateCompanion(MiniSite.Discord, new Uri("https://discord.com/app"));
        try
        {
            companion.Show();
            await companion.InitializeAsync();
            CoreWebView2 core = await WaitForValueAsync(() => _companionCores.Keys.FirstOrDefault(item =>
                item.DocumentTitle.StartsWith("WCM discord.com", StringComparison.Ordinal)), "the companion page");
            string home = core.Source;
            await MarkPageAsync(core);

            await OpenWindowAsync(core, "https://www.youtube.com/watch?v=wcmcompanion");
            await WaitForAppPageAsync(MiniSite.YouTube, "WCM www.youtube.com/watch");
            await ClickLinkAsync(core, "https://shop.example.test/from-companion");
            await WaitForTabAsync("WCM shop.example.test/from-companion");
            await ClickLinkAsync(core, "wcm-selftest-app://companion");
            await RunAsUserAsync(core, "0");
            await WaitUntilAsync(() => _handledElsewhere.Count == 0, "the stopped navigations to settle");
            await RequireUntouchedAsync(core, home, "The companion");
            Require(_fixtureLaunches.Count == 0 && !IsSiteInitialized(MiniSite.Discord),
                "The companion reached an external program or created the main Discord view.");
        }
        finally { companion.Close(); }
        Require(_companionCores.Count == 0, "The closed companion is still tracked.");
    }
}
