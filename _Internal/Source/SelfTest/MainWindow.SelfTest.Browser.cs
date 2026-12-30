using System.IO;
using System.Windows;
using System.Windows.Automation;
using Microsoft.Web.WebView2.Core;
using WpfMenuItem = System.Windows.Controls.MenuItem;

namespace WorkChatMini;

// 2.68.0: many tabs, moving them, private tabs, the bookmarks bar and the browser menu.
public partial class MainWindow
{
    private static string[] MenuNames(System.Windows.Controls.ItemsControl menu) =>
        menu.Items.OfType<WpfMenuItem>().Select(AutomationProperties.GetName).ToArray();

    private async Task VerifyTabMovingSelfTest()
    {
        MaxBrowserTabs = AppSettings.MaxBrowserTabs;
        BrowserTabState[] tabs = await OpenSelfTestTabsAsync(3, load: false);
        UpdateLayout();
        double Right(FrameworkElement item) => item.TranslatePoint(new System.Windows.Point(item.ActualWidth, 0), BrowserTabRow).X;
        double gap = BrowserNewTabButton.TranslatePoint(default, BrowserTabRow).X - Right(tabs[2].TabRoot!);
        Require(gap is >= 0 and <= 16, $"New tab stands {gap:0} DIP away from the last tab.");

        BrowserTabState active = _activeBrowserTab!;
        BrowserTabState[] Order() => BrowserTabsPanel.Children.OfType<System.Windows.Controls.Border>().Select(root => (BrowserTabState)root.Tag).ToArray();
        _browserTabDrag!.DragForTest(tabs[2].TabRoot!, 0);
        await WaitUntilAsync(() => _activeBrowserTab == tabs[2], "the dragged tab to be shown", 8000);
        Require(_browserTabs.SequenceEqual(new[] { tabs[2], active, tabs[0], tabs[1] }) && Order().SequenceEqual(_browserTabs),
            "Dragging the last tab to the front gave: " + string.Join(", ", _browserTabs.Select(tab => tab.Id)));
        UpdateLayout();
        _browserTabDrag.DragForTest(tabs[2].TabRoot!, 5000);
        Require(_browserTabs[^1] == tabs[2] && Order().SequenceEqual(_browserTabs), "Dragging a tab past the end lost it.");
        MoveBrowserTab(tabs[2], -1);
        Require(_browserTabs[^2] == tabs[2] && Order().SequenceEqual(_browserTabs), "The keyboard cannot move a tab.");
        PersistBrowserTabs();
        Require(_settings.BrowserTabUrls.SequenceEqual(_browserTabs.Select(tab => tab.IsBlank ? "about:blank" : tab.Url)), "The new order is not saved.");

        while (_browserTabs.Count < 24)
            Require(await AddBrowserTabAsync($"https://saved.example.test/{_browserTabs.Count}", activate: false) is not null, "A tab was refused.");
        UpdateLayout();
        Require(_browserTabs.Count(tab => tab.Initialized) <= 1 && FullyInside(BrowserNewTabButton, BrowserTabRow) && BrowserTabListButton.IsVisible,
            "Many tabs load pages, or push New tab out of the window.");
        Require(MenuNames(BuildTabMenu(_browserTabs[3])).Contains("Close other tabs"), "The tab menu is incomplete.");
        await CloseBrowserTabsAsync(_browserTabs[1], _browserTabs.Skip(2));
        Require(_browserTabs.Count == 2, "Close tabs to the right left some open.");
    }

    // A private tab shares nothing with the others and leaves nothing behind in Tapple.
    private async Task VerifyPrivateTabSelfTest()
    {
        BrowserTabState[] open = await OpenSelfTestTabsAsync(1, load: true);
        await open[0].WebView.CoreWebView2.ExecuteScriptAsync("document.cookie='side=normal;path=/'");
        PersistBrowserTabs();
        string[] saved = _settings.BrowserTabUrls.ToArray();
        await OpenPrivateTabAsync();
        Require(_activeBrowserTab is { Private: true, IsBlank: true } && _privateNote is { IsVisible: true } && !BrowserRecentPanel.IsVisible,
            "The private page does not say what it is.");
        BrowserTabState tab = _activeBrowserTab!;
        await NavigateActiveBrowserTabAsync(_selfTestServer!.Url("private-page"));
        await WaitForPageAsync(tab);
        CoreWebView2 core = tab.WebView.CoreWebView2;
        Require(core.Profile.IsInPrivateModeEnabled && !core.Settings.IsPasswordAutosaveEnabled, "The tab is not private.");
        string cookies = await core.ExecuteScriptAsync("document.cookie");
        Require(cookies == "\"\"", "A private tab sees the cookies of the other tabs.");
        await core.ExecuteScriptAsync("document.cookie='side=private;path=/'");
        Require((await open[0].WebView.CoreWebView2.ExecuteScriptAsync("document.cookie")).Contains("side=normal", StringComparison.Ordinal),
            "A private cookie reached the other tabs.");
        PersistBrowserTabs();
        Require(_settings.BrowserTabUrls.SequenceEqual(saved) && !_browserHistory!.Recent(50).Any(entry => entry.Url.Contains("private-page", StringComparison.Ordinal)) &&
            LogHost(tab) == "private" && LiveCores().All(live => !live.Profile.IsInPrivateModeEnabled), "A private page was kept somewhere.");
        ToggleBrowserTabPin(tab);
        await HibernateBrowserTabAsync(tab, "self-test");
        Require(!tab.Pinned && tab.Initialized, "A private tab was pinned or released.");

        int undo = _recentlyClosedBrowserTabs.Count;
        await CloseBrowserTabAsync(tab);
        Require(_recentlyClosedBrowserTabs.Count == undo, "A closed private tab can be reopened.");
        await Task.Delay(1500);
        await OpenPrivateTabAsync(_selfTestServer.Url("private-again"));
        await WaitForPageAsync(_activeBrowserTab!);
        Require(await _activeBrowserTab!.WebView.CoreWebView2.ExecuteScriptAsync("document.cookie") == "\"\"", "The private session outlived its last tab.");
        Require((await open[0].WebView.CoreWebView2.ExecuteScriptAsync("document.cookie")).Contains("side=normal", StringComparison.Ordinal),
            "Closing the private tab cleared the normal profile.");
    }

    private async Task VerifyBookmarkBarSelfTest()
    {
        await SwitchToSiteAsync(MiniSite.Web);
        UpdateBrowserNewTabOverlay();
        await SettleForCaptureAsync();
        Require(!BookmarkBarShown && _bookmarkBar is { IsVisible: false } && _bookmarkPanel!.IsVisible, $"An empty bookmarks bar takes room: shown={BookmarkBarShown}, bar={_bookmarkBar?.IsVisible}, panel={_bookmarkPanel?.IsVisible}, blank={_activeBrowserTab?.IsBlank}, site={_activeSite}.");
        for (int i = 0; i < 30; i++)
            AddBookmark(new BrowserShortcutEntry { Name = $"Bookmark number {i}", Url = $"https://example.com/{i}" });
        UpdateLayout();
        ArrangeBookmarkBar();
        System.Windows.Controls.Button[] all = _bookmarkBarItems!.Children.OfType<System.Windows.Controls.Button>().ToArray();
        int shown = all.Count(button => button.Visibility == Visibility.Visible);
        Require(_bookmarkBar!.IsVisible && !_bookmarkPanel!.IsVisible && all.Length == 30 && shown is > 0 and < 30 && _bookmarkMore!.Visibility == Visibility.Visible &&
            BuildHiddenBookmarksMenu().Items.Count == 30 - shown, $"The bar shows {shown} of {all.Length} bookmarks and loses some.");
        UpdateLayout();
        Require(FullyInside(_bookmarkMore!, BrowserSurfaceGrid) && FullyInside(all[shown - 1], BrowserSurfaceGrid), "The bar is wider than the window.");
        string second = _settings.BrowserBookmarks[1].Url;
        _bookmarkDrag!.DragForTest(all[1], 0);
        Require(_settings.BrowserBookmarks[0].Url == second, "Dragging does not reorder the bookmarks.");
        ToggleBookmarkBar();
        Require(!_bookmarkBar!.IsVisible && _bookmarkPanel!.IsVisible, "The bar cannot be hidden.");

        string[] menu = MenuNames(BuildBrowserMenu());
        Require(menu.SequenceEqual(new[] { "New tab", "New private tab", "History", "Bookmarks", "Downloads", "Zoom", "Print…", "Find on page",
            "Passwords", "Clear browsing data…", "Settings" }), "The menu changed: " + string.Join(", ", menu));
        double before = _settings.WebZoom;
        _settings.WebZoom = 1.0;
        StepZoom(MiniSite.Web, 1);
        Require(_settings.WebZoom == 1.1, $"Zoom in went to {_settings.WebZoom}.");
        StepZoom(MiniSite.Web, -1);
        StepZoom(MiniSite.Web, -1);
        Require(_settings.WebZoom == 0.9, $"Zoom out went to {_settings.WebZoom}.");
        _settings.WebZoom = before;
        Require(_browserTabs.All(tab => !tab.Initialized), "Bookmarks created a WebView.");
    }

    private async Task VerifySiteIconsSelfTest()
    {
        string folder = Path.Combine(AppRuntime.DataDirectory, "SiteIconSelfTest");
        var store = new SiteIconStore(folder);
        store.Clear();
        byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        store.Add("https://www.example.com/a", png, SiteIconStore.Decode(png) ?? throw new InvalidOperationException("A PNG was not read."));
        Require(new SiteIconStore(folder).Find("https://example.com/b") is not null && store.Find("https://other.example/") is null &&
            SiteIconStore.Decode(new byte[] { 1, 2, 3 }) is null, "Site icons are not kept by site, or damaged ones are used.");
        store.Clear();
        Require(!Directory.Exists(folder) && store.Find("https://example.com/") is null, "Clearing history keeps the icons.");

        // Asked from the site itself: the usual file first, then what its page names, and never a private address.
        Require(SiteIconFetcher.MayAsk("https://mail.example.com/u/0", out _) && !new[] { "http://example.com/", "https://localhost/", "https://192.168.1.1/",
            "https://printer.local/", "https://user:pw@example.com/", "https://example.com:8443/", "about:blank" }.Any(url => SiteIconFetcher.MayAsk(url, out _)), "An icon would be asked from the wrong place.");
        var asked = new List<string>();
        Task<(byte[] Body, Uri From)?> Answer(Uri address, int limit, CancellationToken token)
        {
            asked.Add(address.AbsoluteUri);
            byte[]? body = address.AbsolutePath switch
            {
                "/" => System.Text.Encoding.UTF8.GetBytes("<html><LINK rel='shortcut icon' href=\"/a.svg\"><link href=/static/i.png?a=1&amp;b=2 rel=icon><link rel=stylesheet href=/x.css>"),
                "/static/i.png" => png,
                "/favicon.ico" when address.Host == "plain.example.com" => png,
                _ => null
            };
            return Task.FromResult(body is null ? ((byte[], Uri)?)null : (body, address.Host == "moved.example.com" ? new Uri("https://login.example.org/") : address));
        }
        var fetcher = new SiteIconFetcher(Answer);
        Require((await fetcher.FetchAsync(new Uri("https://plain.example.com/deep/page"), default))?.How == "favicon.ico" && asked.Count == 1, "The usual icon file is not used.");
        Require((await fetcher.FetchAsync(new Uri("https://linked.example.com/deep"), default))?.How == "page link" && asked[^1].EndsWith("/static/i.png?a=1&b=2", StringComparison.Ordinal),
            "The icon named by the page is not found.");
        Require(await fetcher.FetchAsync(new Uri("https://moved.example.com/"), default) is null, "The icon of a sign-in page was taken for the site's.");
        _askedSiteIcons.Clear();
        _siteIcons.Clear();
        _settings.BrowserShortcuts = new List<BrowserShortcutEntry>();
        _siteIconFetcher = fetcher;
        try
        {
            AddBookmark(new BrowserShortcutEntry { Name = "Plain", Url = "https://plain.example.com/n5" });
            await WaitUntilAsync(() => _siteIcons.Find("https://plain.example.com/") is not null, "the icon of a page that was never opened", 5000);
        }
        finally
        {
            _siteIconFetcher = null;
            _siteIcons.Clear();
        }

        // Old versions leave their unpacked files behind; only those may go.
        string home = Path.Combine(AppRuntime.DataDirectory, "RuntimeSelfTest", ".net", "WorkChatMini");
        string[] names = { "RunningNow12=", "OldVersion1=", "FreshOther1=", "Not an id" };
        foreach (string name in names)
        {
            Directory.CreateDirectory(Path.Combine(home, name));
            File.WriteAllText(Path.Combine(home, name, "a.dll"), "x");
            Directory.SetLastWriteTimeUtc(Path.Combine(home, name), DateTime.UtcNow.AddDays(name.StartsWith("Fresh", StringComparison.Ordinal) ? 0 : -5));
        }
        (int folders, long bytes) = OldRuntimeFiles.Remove(Path.Combine(home, names[0]) + Path.DirectorySeparatorChar, DateTime.UtcNow);
        Require(folders == 1 && bytes == 1 && !Directory.Exists(Path.Combine(home, names[1])) &&
            new[] { 0, 2, 3 }.All(i => Directory.Exists(Path.Combine(home, names[i]))), "Cleaning old .NET files took the wrong folders.");
        Require(OldRuntimeFiles.Remove(AppRuntime.DataDirectory, DateTime.UtcNow.AddYears(1)).Folders == 0, "Cleaning ran outside the .NET folder.");
        Directory.Delete(Path.Combine(AppRuntime.DataDirectory, "RuntimeSelfTest"), recursive: true);
    }
}
