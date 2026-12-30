using Microsoft.Web.WebView2.Core;
using System.Windows;

namespace WorkChatMini;

// Web tabs that links open: from app views, from companion windows and from other Web tabs.
public partial class MainWindow
{
    // Views loading a file link while every tab slot is taken. Never shown; they last only until
    // the download ends, or are dropped if a page turns up instead.
    private readonly List<BrowserTabState> _linkCarriers = new();

    private async Task OpenLinkInWebAsync(string url, MiniSite source, bool file)
    {
        RestoreBrowserTabSlots();
        BrowserTabState? tab = file ? null : UnusedBlankTab();
        if (tab is null)
        {
            if (_browserTabs.Count < MaxBrowserTabs)
            {
                tab = CreateBrowserTabState(url);
            }
            else if (file)
            {
                tab = CreateBrowserTabState(url);
                _browserTabs.Remove(tab);
                _linkCarriers.Add(tab);
            }
            else
            {
                BringShellForward();
                ShowNotice($"All {MaxBrowserTabs} Web tabs are in use, so the link was not opened.",
                    "Open in current tab", () => OpenLinkInCurrentTabAsync(url));
                return;
            }
        }

        // The address is used exactly as received: signed file addresses do not survive rewriting.
        tab.Url = url;
        tab.Title = BrowserTitleFromUrl(url);
        TrackRestorableBrowserUrl(tab, url);
        MarkOpenedForLink(tab, source, follow: LinkRouter.Classify(url).Class == LinkClass.Web);
        PermitBrowserNavigation(tab, url);
        UpdateBrowserTabStrip();
        QueuePersistBrowserTabs();
        if (!file)
        {
            await RevealBrowserTabAsync(tab);
            return;
        }
        tab.RevealWhenShown = true;
        await EnsureBrowserTabInitializedAsync(tab);
    }

    // A blank tab nobody has used yet is filled instead of taking another slot.
    private BrowserTabState? UnusedBlankTab(bool isPrivate = false) =>
        _browserTabs.FirstOrDefault(tab => tab is { IsBlank: true, Initialized: false, Pinned: false, Closing: false } && tab.Private == isPrivate);

    private static void MarkOpenedForLink(BrowserTabState tab, MiniSite source, bool follow)
    {
        tab.OpenedForLink = true;
        tab.HasShownPage = false;
        tab.ReturnSite = source;
        tab.FollowNextNavigation = follow;
    }

    private async Task OpenLinkInCurrentTabAsync(string url)
    {
        await SwitchToSiteAsync(MiniSite.Web);
        await NavigateActiveBrowserTabAsync(url);
    }

    private async Task RevealBrowserTabAsync(BrowserTabState tab)
    {
        if (tab.Closing || !_browserTabs.Contains(tab))
            return;
        BringShellForward();
        // Selected first, so showing Web does not also load the tab that was current before.
        if (_activeBrowserTab is not null && _activeBrowserTab != tab)
            _activeBrowserTab.WebView.Visibility = Visibility.Collapsed;
        _activeBrowserTab = tab;
        await SwitchToSiteAsync(MiniSite.Web);
        if (!tab.Closing)
            await ActivateBrowserTabAsync(tab);
    }

    private async void Browser_NewWindowRequested(BrowserTabState source, CoreWebView2NewWindowRequestedEventArgs e)
    {
        string uri = e.Uri ?? string.Empty;
        if (AdBlockNuisanceGuard.IsKnownNuisancePage(uri))
        {
            e.Handled = true;
            LogAdBlockAutoPageSuppressed("WebPopup", uri, e.IsUserInitiated, hostRequested: false);
            return;
        }
        if (source.Closing)
        {
            e.Handled = true;
            return;
        }

        CoreWebView2? core = source.WebView.CoreWebView2;
        LinkDecision decision = LinkRouter.Decide(new LinkRequest(LinkSurface.WebTab, LinkApp.None, core?.Source, uri,
            Popup: true, e.IsUserInitiated, SizedPopup: e.WindowFeatures?.HasSize == true));
        // The apps are signed in, so a private tab keeps its links to itself.
        if (source.Private && decision.Action is LinkAction.OpenInApp or LinkAction.OpenInWeb && IsHttpOrHttpsUri(uri) ||
            decision.Action == LinkAction.OpenInApp && IsLocked(SiteOf(decision.Destination)))
            decision = new LinkDecision(LinkAction.PopupTab);
        switch (decision.Action)
        {
            case LinkAction.PopupTab:
                await HostPopupInWebTabAsync(e, uri, MiniSite.Web, source);
                return;
            case LinkAction.OpenInApp:
                e.Handled = true;
                LogRoute("popup", LinkSurface.WebTab, MiniSite.Web, decision, uri);
                DispatchLink(() => OpenRoutedLinkAsync(decision, MiniSite.Web, uri));
                return;
            case LinkAction.ExternalScheme:
                e.Handled = true;
                try
                {
                    // mailto: and tel: go back into the same WebView2, whose own confirmation decides.
                    if (core is not null && LinkRouter.IsConfirmableScheme(uri))
                    {
                        _confirmableLinks[core] = uri;
                        if (PageUriPolicy.TryHandToWebView2(uri, target => core.Navigate(target)))
                            return;
                    }
                    HandleExternalLink(LinkSurface.WebTab, MiniSite.Web, core, source, uri, e.IsUserInitiated);
                }
                catch (Exception ex)
                {
                    AppLogger.Warn("BROWSER", $"External popup routing failed | tab={source.Id} | scheme={SafeUriScheme(uri)} | {ex.Message}");
                }
                return;
            default:
                e.Handled = true;
                AppLogger.Info("BROWSER", e.IsUserInitiated
                    ? $"Popup blocked by URI policy | tab={source.Id} | scheme={SafeUriScheme(uri)}"
                    : $"Popup blocked | tab={source.Id} | host={LogHost(source, uri)} | userInitiated=false");
                return;
        }
    }

    // Hands WebView2 a Web tab as the new window, so the opener relationship of window.open survives.
    private async Task HostPopupInWebTabAsync(CoreWebView2NewWindowRequestedEventArgs e, string uri,
        MiniSite source, BrowserTabState? opener)
    {
        CoreWebView2Deferral deferral = e.GetDeferral();
        BrowserTabState? popupTab = null;
        bool popupAttached = false;
        try
        {
            e.Handled = true;
            bool sized = e.WindowFeatures?.HasSize == true;
            LinkClass kind = LinkRouter.Classify(uri).Class;
            RestoreBrowserTabSlots();
            bool isPrivate = opener is { Private: true };
            popupTab = UnusedBlankTab(isPrivate);
            if (popupTab is null && _browserTabs.Count >= MaxBrowserTabs)
            {
                // No tab is replaced without being asked. A sign-in window cannot work that way at all.
                BringShellForward();
                bool replaceable = !sized && kind is LinkClass.Web or LinkClass.App;
                ShowNotice($"All {MaxBrowserTabs} Web tabs are in use. Close one, then open the link again.",
                    replaceable ? "Open in current tab" : null,
                    replaceable ? () => OpenLinkInCurrentTabAsync(uri) : null);
                AppLogger.Info("BROWSER", $"Popup not opened, tab limit reached | source={source} | host={LogHost(opener, uri)}");
                return;
            }
            // Next to the page it came from, as in other browsers.
            popupTab ??= CreateBrowserTabState(uri, isPrivate: isPrivate, after: opener);
            // A real window.open("about:blank") needs a live view the opener can write to, so it
            // must not be treated as the lightweight new-tab page.
            popupTab.Url = uri;
            popupTab.Title = BrowserTitleFromUrl(uri);
            MarkOpenedForLink(popupTab, source, follow: !sized && kind == LinkClass.Web);
            popupTab.OpenedByPage = true;
            UpdateBrowserTabStrip();

            Task initialization = InitializeBrowserTabCoreAsync(popupTab, navigate: false);
            popupTab.InitializationTask = initialization;
            try
            {
                await initialization;
            }
            finally
            {
                if (ReferenceEquals(popupTab.InitializationTask, initialization))
                    popupTab.InitializationTask = null;
            }

            CoreWebView2 popupCore = (popupTab.Initialized ? popupTab.WebView.CoreWebView2 : null) ??
                throw new InvalidOperationException("Popup WebView2 controller did not initialize.");
            e.NewWindow = popupCore;
            popupAttached = true;
            if (kind == LinkClass.FileHost)
                popupTab.RevealWhenShown = true;
            else
                await RevealBrowserTabAsync(popupTab);
            QueuePersistBrowserTabs();
            AppLogger.Info("BROWSER",
                $"Popup attached to Tapple tab | tab={popupTab.Id} | source={source} | opener={opener?.Id ?? 0} | host={LogHost(opener, uri)}");
        }
        catch (Exception ex)
        {
            if (!popupAttached && popupTab is not null && _browserTabs.Remove(popupTab))
            {
                popupTab.Closing = true;
                BrowserWebViewHost.Children.Remove(popupTab.WebView);
                try { popupTab.WebView.Dispose(); } catch { }
                if (_activeBrowserTab == popupTab)
                    _activeBrowserTab = _browserTabs.FirstOrDefault();
                UpdateBrowserTabStrip();
                UpdateBrowserNavigationUi();
                UpdateBrowserNewTabOverlay();
            }
            AppLogger.Warn("BROWSER", $"Popup handling failed | source={source} | host={LogHost(opener, uri)} | {ex.Message}");
        }
        finally
        {
            deferral.Complete();
        }
    }

    // A server redirect that continues a link the user opened may still belong to an app.
    private static LinkDecision FollowLinkRedirect(BrowserTabState tab, CoreWebView2NavigationStartingEventArgs e,
        bool userLink, LinkDecision decision)
    {
        if (!e.IsRedirected)
        {
            bool follow = tab.FollowNextNavigation || userLink && decision.Action == LinkAction.Proceed;
            tab.FollowNextNavigation = false;
            tab.FollowedNavigationId = follow ? e.NavigationId : null;
            tab.FollowStartUrl = follow ? e.Uri : null;
            return decision;
        }
        if (tab.FollowedNavigationId != e.NavigationId)
            return decision;
        LinkDecision followed = LinkRouter.DecideRedirect(tab.FollowStartUrl, e.Uri);
        if (followed.Action != LinkAction.OpenInApp)
            return decision;
        tab.FollowedNavigationId = null;
        return followed;
    }

    private void BrowserCore_ContentLoading(object? sender, CoreWebView2ContentLoadingEventArgs e)
    {
        BrowserTabState? tab = FindBrowserTabForCore(sender);
        if (tab is null || sender is not CoreWebView2 core)
            return;
        _shownPages[core] = (e.NavigationId, e.IsErrorPage);
        tab.HasShownPage = true;
        if (!tab.RevealWhenShown)
            return;
        tab.RevealWhenShown = false;
        if (_linkCarriers.Contains(tab))
        {
            string url = tab.Url;
            DispatchLink(async () =>
            {
                await RetireLinkTabAsync(tab, returnToSource: false);
                ShowNotice($"All {MaxBrowserTabs} Web tabs are in use, so the link was not opened.",
                    "Open in current tab", () => OpenLinkInCurrentTabAsync(url));
            });
            return;
        }
        DispatchLink(() => RevealBrowserTabAsync(tab));
    }

    private void BrowserCore_WindowCloseRequested(object? sender, object e)
    {
        BrowserTabState? tab = FindBrowserTabForCore(sender);
        if (tab is not { OpenedByPage: true })
            return;
        DispatchLink(async () =>
        {
            if (tab.Closing)
                return;
            bool shown = tab == _activeBrowserTab && _activeSite == MiniSite.Web;
            await CloseBrowserTabAsync(tab, remember: false);
            if (shown && tab.ReturnSite is { } back && back != MiniSite.Web)
                await SwitchToSiteAsync(back);
        });
    }

    // Removes a tab that was opened for a link and never showed a page, such as a pure download.
    // Its view is released only after its downloads have ended.
    private async Task RetireLinkTabAsync(BrowserTabState tab, bool returnToSource)
    {
        bool carrier = _linkCarriers.Contains(tab);
        int index = _browserTabs.IndexOf(tab);
        if (tab.Closing || !carrier && index < 0)
            return;
        bool shown = tab == _activeBrowserTab && _activeSite == MiniSite.Web;
        tab.Closing = true;
        if (tab.Initialized && tab.WebView.CoreWebView2 is { } core)
        {
            DetachBrowserCoreHandlers(core);
            ForgetLinkState(core);
        }
        tab.WebView.Visibility = Visibility.Collapsed;
        if (carrier)
            _linkCarriers.Remove(tab);
        else
            _browserTabs.Remove(tab);
        if (_browserTabs.Count == 0)
            CreateBrowserTabState("about:blank");
        if (_activeBrowserTab == tab)
            _activeBrowserTab = _browserTabs[Math.Clamp(index, 0, _browserTabs.Count - 1)];
        UpdateBrowserTabStrip();
        UpdateBrowserNavigationUi();
        UpdateBrowserNewTabOverlay();
        QueuePersistBrowserTabs();
        if (shown && returnToSource)
        {
            if (tab.ReturnSite is { } back && back != MiniSite.Web)
                await SwitchToSiteAsync(back);
            else if (_activeBrowserTab is not null)
                await ActivateBrowserTabAsync(_activeBrowserTab);
        }
        await WaitForBrowserDownloadsBeforeDisposeAsync(tab);
        BrowserWebViewHost.Children.Remove(tab.WebView);
        await DisposeBrowserWebViewDeferredAsync(tab.WebView, tab.Id, "link");
    }
}
