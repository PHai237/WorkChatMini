using Microsoft.Web.WebView2.Core;
using System.Windows;
using System.Windows.Threading;

namespace WorkChatMini;

// Carries out LinkRouter decisions for app views, Web tabs and companion windows. A link that
// belongs somewhere else is stopped in the view it came from, so that view keeps its page.
public partial class MainWindow
{
    private static readonly TimeSpan LinkRepeatWindow = TimeSpan.FromSeconds(30);

    // Address a not-yet-created app view should load instead of its home page.
    private readonly Dictionary<MiniSite, string> _initialSiteUrls = new();
    // Navigations Tapple stopped or handed over: their completion is not a page failure.
    private readonly HashSet<(CoreWebView2 Core, ulong Id)> _handledElsewhere = new();
    private readonly Dictionary<CoreWebView2, string> _confirmableLinks = new();
    private (string Link, DateTimeOffset At) _lastLinkFallback;
    private (string Scheme, DateTimeOffset At) _lastBlockedLinkNotice;
    // Set only by the self-test, to serve app addresses from fixtures before a view loads anything.
    private Action<CoreWebView2>? _selfTestCoreSetup;

    private static LinkApp AppOf(MiniSite site) => site switch
    {
        MiniSite.Messenger => LinkApp.Messenger,
        MiniSite.Facebook => LinkApp.Facebook,
        MiniSite.YouTube => LinkApp.YouTube,
        MiniSite.Discord => LinkApp.Discord,
        MiniSite.Zalo => LinkApp.Zalo,
        _ => LinkApp.None
    };

    private static MiniSite SiteOf(LinkApp app) => app switch
    {
        LinkApp.Messenger => MiniSite.Messenger,
        LinkApp.Facebook => MiniSite.Facebook,
        LinkApp.YouTube => MiniSite.YouTube,
        LinkApp.Discord => MiniSite.Discord,
        LinkApp.Zalo => MiniSite.Zalo,
        _ => MiniSite.Web
    };

    private string TakeInitialSiteUrl(MiniSite site, string fallback) =>
        _initialSiteUrls.Remove(site, out string? url) ? url : fallback;

    // Returns true when the navigation was stopped here and the caller must not treat it as a load.
    private bool TryRouteNavigation(LinkSurface surface, MiniSite site, CoreWebView2 core, BrowserTabState? tab,
        CoreWebView2NavigationStartingEventArgs e, bool ownAddress = false)
    {
        bool userLink = !ownAddress && e.IsUserInitiated &&
            e.NavigationKind == CoreWebView2NavigationKind.NewDocument;
        LinkDecision decision = LinkRouter.Decide(new LinkRequest(surface, AppOf(site), core.Source, e.Uri,
            Popup: false, userLink, e.IsRedirected));
        if (tab is not null)
            decision = FollowLinkRedirect(tab, e, userLink, decision);
        // The apps are signed in, so a private tab keeps its links to itself.
        if (tab is { Private: true } && decision.Action is LinkAction.OpenInApp or LinkAction.OpenInWeb)
            return false;
        // A locked app stays closed; its page opens where the link is.
        if (tab is not null && decision.Action == LinkAction.OpenInApp && IsLocked(SiteOf(decision.Destination)))
            return false;

        string target = e.Uri;
        switch (decision.Action)
        {
            case LinkAction.ExternalScheme:
                if (MayConfirmExternalLink(surface, core, target, e.IsUserInitiated))
                {
                    _confirmableLinks[core] = target;
                    _handledElsewhere.Add((core, e.NavigationId));
                    return true;
                }
                StopNavigation(core, e);
                HandleExternalLink(surface, site, core, tab, target, e.IsUserInitiated);
                return true;

            case LinkAction.OpenInApp:
            case LinkAction.OpenInWeb:
                StopNavigation(core, e);
                LogRoute("navigation", surface, site, decision, target);
                bool emptyTab = tab is { OpenedForLink: true, HasShownPage: false };
                DispatchLink(async () =>
                {
                    if (emptyTab)
                        await RetireLinkTabAsync(tab!, returnToSource: false);
                    await OpenRoutedLinkAsync(decision, site, target);
                });
                return true;

            default:
                return false;
        }
    }

    private void StopNavigation(CoreWebView2 core, CoreWebView2NavigationStartingEventArgs e)
    {
        e.Cancel = true;
        _handledElsewhere.Add((core, e.NavigationId));
    }

    private bool ConsumeHandledNavigation(CoreWebView2? core, ulong navigationId) =>
        core is not null && _handledElsewhere.Remove((core, navigationId));

    private void ForgetLinkState(CoreWebView2 core)
    {
        _confirmableLinks.Remove(core);
        _handledElsewhere.RemoveWhere(item => ReferenceEquals(item.Core, core));
    }

    // mailto: and tel: keep WebView2's own confirmation, and only after something the user did.
    private bool MayConfirmExternalLink(LinkSurface surface, CoreWebView2 core, string link, bool userInitiated) =>
        surface != LinkSurface.Companion && LinkRouter.IsConfirmableScheme(link) &&
        (userInitiated || _confirmableLinks.TryGetValue(core, out string? approved) && approved == link);

    // Reached for what never raised a top-level NavigationStarting, such as a frame asking for an app.
    private void HandleExternalSchemeLaunch(LinkSurface surface, CoreWebView2 core,
        CoreWebView2LaunchingExternalUriSchemeEventArgs e)
    {
        bool approved = _confirmableLinks.Remove(core, out string? link) && link == e.Uri;
        if (approved || MayConfirmExternalLink(surface, core, e.Uri, e.IsUserInitiated))
        {
            AppLogger.Info("LINK", $"External link left to WebView2 confirmation | surface={surface} | scheme={SafeUriScheme(e.Uri)}");
            return;
        }
        e.Cancel = true;
        ReportBlockedLink(surface, core, e.Uri, e.IsUserInitiated);
    }

    // A frame asking for another program is stopped before WebView2 gets as far as a launch.
    private void HandleFrameNavigation(LinkSurface surface, object? sender,
        CoreWebView2NavigationStartingEventArgs e)
    {
        if (sender is not CoreWebView2 core || LinkRouter.IsConfirmableScheme(e.Uri) ||
            LinkRouter.Classify(e.Uri).Class != LinkClass.ExternalScheme)
            return;
        e.Cancel = true;
        ReportBlockedLink(surface, core, e.Uri, userInitiated: false);
    }

    private void HandleExternalLink(LinkSurface surface, MiniSite site, CoreWebView2? core, BrowserTabState? tab,
        string link, bool userInitiated)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (LinkRouter.TryGetWebFallback(link, out string fallback) &&
            !UrlsEquivalent(core?.Source, fallback) &&
            !(_lastLinkFallback.Link == fallback && now - _lastLinkFallback.At < LinkRepeatWindow))
        {
            // Remembered so a page that asks for the app again cannot start a loop.
            _lastLinkFallback = (fallback, now);
            AppLogger.Info("LINK", $"App link replaced by its web fallback | surface={surface} | host={LogHost(tab, fallback)}");
            ShowLinkNotice(surface, core, "Opened the web version of this link.");
            DispatchLink(async () =>
            {
                if (surface == LinkSurface.WebTab && tab is { Closing: false } && tab.WebView.CoreWebView2 is { } own)
                {
                    PermitBrowserNavigation(tab, fallback);
                    own.Navigate(fallback);
                    return;
                }
                LinkTarget target = LinkRouter.Classify(fallback);
                await OpenRoutedLinkAsync(new LinkDecision(
                    target.Class == LinkClass.App ? LinkAction.OpenInApp : LinkAction.OpenInWeb, target.App), site, fallback);
            });
            return;
        }
        ReportBlockedLink(surface, core, link, userInitiated);
    }

    private void ReportBlockedLink(LinkSurface surface, CoreWebView2? core, string link, bool userInitiated)
    {
        string scheme = SafeUriScheme(link);
        AppLogger.Info("LINK", $"External link not opened | surface={surface} | scheme={scheme} | userInitiated={userInitiated}");
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (!userInitiated && _lastBlockedLinkNotice.Scheme == scheme && now - _lastBlockedLinkNotice.At < LinkRepeatWindow)
            return;
        _lastBlockedLinkNotice = (scheme, now);
        ShowLinkNotice(surface, core, $"That link asks for another program ({scheme}:). Tapple did not open it.");
    }

    // A popup from an app view or a companion window.
    private void HandleAppPopup(LinkSurface surface, MiniSite site, CoreWebView2? ownCore,
        CoreWebView2NewWindowRequestedEventArgs e)
    {
        // Handled must be set, otherwise WebView2 opens its own window.
        e.Handled = true;
        string uri = e.Uri ?? string.Empty;
        if (AdBlockNuisanceGuard.IsKnownNuisancePage(uri))
        {
            LogAdBlockAutoPageSuppressed(site + "Popup", uri, e.IsUserInitiated, hostRequested: false);
            return;
        }

        LinkDecision decision = LinkRouter.Decide(new LinkRequest(surface, AppOf(site), null, uri,
            Popup: true, e.IsUserInitiated, SizedPopup: e.WindowFeatures?.HasSize == true));
        if (!PageUriPolicy.IsWeb(uri))
        {
            // App views only ever open web pages; an app link may still name a web fallback.
            _popupsBlockedByUriPolicy++;
            AppLogger.Info("BROWSER", $"Popup blocked by URI policy | source={site} | scheme={SafeUriScheme(uri)} | userInitiated={e.IsUserInitiated}");
            if (decision.Action == LinkAction.ExternalScheme)
                HandleExternalLink(surface, site, ownCore, null, uri, e.IsUserInitiated);
            return;
        }

        switch (decision.Action)
        {
            case LinkAction.Block:
                AppLogger.Info("BROWSER", $"Automatic popup blocked | source={site} | host={SafeHost(uri)} | userInitiated=false");
                return;
            case LinkAction.PopupTab:
                LogRoute("popup", surface, site, decision, uri);
                _ = HostPopupInWebTabAsync(e, uri, site, opener: null);
                return;
            case LinkAction.OpenHere when surface == LinkSurface.Companion:
                LogRoute("popup", surface, site, decision, uri);
                // Never navigate synchronously inside NewWindowRequested.
                DispatchLink(() => { ownCore?.Navigate(uri); return Task.CompletedTask; });
                return;
            case LinkAction.OpenHere:
                decision = new LinkDecision(LinkAction.OpenInApp, AppOf(site));
                break;
        }
        LogRoute("popup", surface, site, decision, uri);
        DispatchLink(() => OpenRoutedLinkAsync(decision, site, uri));
    }

    private static void LogRoute(string trigger, LinkSurface surface, MiniSite source, LinkDecision decision, string uri) =>
        AppLogger.Info("LINK",
            $"Routed | trigger={trigger} | surface={surface} | source={source} | action={decision.Action} | " +
            $"destination={decision.Destination} | host={SafeHost(uri)}");

    private void DispatchLink(Func<Task> action) =>
        _ = Dispatcher.BeginInvoke(new Action(async () =>
        {
            if (_isExiting)
                return;
            try { await action(); }
            catch (Exception ex) { AppLogger.Warn("LINK", $"Could not open a link | {ex.Message}"); }
        }), DispatcherPriority.Normal);

    private Task OpenRoutedLinkAsync(LinkDecision decision, MiniSite source, string url) => decision.Action switch
    {
        LinkAction.OpenInApp when IsLocked(SiteOf(decision.Destination)) => OpenLinkInWebAsync(url, source, file: false),
        LinkAction.OpenInApp => OpenLinkInAppAsync(SiteOf(decision.Destination), url),
        LinkAction.OpenFile => OpenLinkInWebAsync(url, source, file: true),
        _ => OpenLinkInWebAsync(url, source, file: false)
    };

    private void BringShellForward()
    {
        if (!IsVisible || WindowState == WindowState.Minimized)
            ShowFromTray();
        else if (!IsActive)
            Activate();
    }

    // Reuses the app's one view; a view that does not exist yet loads the link as its first page.
    private async Task OpenLinkInAppAsync(MiniSite site, string url)
    {
        BringShellForward();
        if (site == MiniSite.Discord && IsDiscordCallProtectionActive())
        {
            ShowNotice("A Discord call is active, so the Discord view was left alone.",
                "Open in a Web tab", () => OpenLinkInWebAsync(url, MiniSite.Discord, file: false));
            return;
        }

        bool initialized = IsSiteInitialized(site);
        bool firstPage = !initialized && !_siteInitializationTasks.ContainsKey(site);
        if (firstPage)
            _initialSiteUrls[site] = url;
        else if (initialized)
            NavigateAppView(site, url);

        try
        {
            await SwitchToSiteAsync(site);
        }
        catch
        {
            _initialSiteUrls.Remove(site);
            throw;
        }
        if (_isExiting)
            return;
        // Either the view was already being created, or its creation did not take the address.
        if (!initialized && (!firstPage || _initialSiteUrls.Remove(site)))
            NavigateAppView(site, url);
    }

    private void NavigateAppView(MiniSite site, string url)
    {
        WakeSiteIfNeeded(site);
        GetWebView(site).CoreWebView2?.Navigate(url);
        _lastSiteUsedAt[site] = DateTimeOffset.UtcNow;
    }
}
