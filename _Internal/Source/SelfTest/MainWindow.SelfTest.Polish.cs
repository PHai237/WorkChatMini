using System.IO;
using System.Windows;
using System.Windows.Input;
using WpfButton = System.Windows.Controls.Button;
using WpfMenuItem = System.Windows.Controls.MenuItem;
using WpfPoint = System.Windows.Point;

namespace WorkChatMini;

// Rail, New Tab, narrow Web chrome, loading and load failure behaviour.
public partial class MainWindow
{
    private WpfButton[] RailApps() => AppSwitcherExpandedPanel.Children.OfType<WpfButton>().ToArray();

    private static bool FullyInside(FrameworkElement element, FrameworkElement host)
    {
        if (!element.IsVisible || !host.IsAncestorOf(element))
            return false;
        Rect bounds = element.TransformToAncestor(host).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
        return bounds.Left >= -0.5 && bounds.Top >= -0.5 &&
            bounds.Right <= host.ActualWidth + 0.5 && bounds.Bottom <= host.ActualHeight + 0.5;
    }

    // A low window keeps every app reachable, and Split and Settings always on screen.
    private async Task VerifyShortWindowRailSelfTest()
    {
        double width = Width, height = Height;
        try
        {
            Width = 960;
            Height = 260;
            UpdateLayout();
            await WaitUntilAsync(() => _railPlan is { Columns: 2 }, "a low, wide window to use two rail columns", 3000);
            await WaitUntilAsync(() => RailApps().All(button => FullyInside(button, RailScroller)),
                "all six apps to be visible at 960x260", 3000);
            Require(FullyInside(SplitButton, SidebarRail) && FullyInside(MoreMenuButton, SidebarRail),
                "Split or Settings left the rail at 960x260.");
            Require(RailApps().All(button => button.ActualWidth >= 36 && button.ActualHeight >= 32),
                "The compact rail shrank the click targets too far.");

            Width = 330;
            Height = 220;
            UpdateLayout();
            await WaitUntilAsync(() => _railPlan is { Columns: 1 } && RailScroller.ScrollableHeight > 0,
                "a small window to scroll the apps", 3000);
            Require(FullyInside(SplitButton, SidebarRail) && FullyInside(MoreMenuButton, SidebarRail),
                "Split or Settings left the rail at 330x220.");
            await SwitchToSiteAsync(MiniSite.Web);
            await WaitUntilAsync(() => FullyInside(WebButton, RailScroller), "the current app to scroll into view", 3000);
            await WaitUntilAsync(() => RailScrollUpButton.IsVisible, "a hint that apps are above", 3000);
            // Keyboard focus brings a hidden app back.
            MessengerButton.Focus();
            await WaitUntilAsync(() => FullyInside(MessengerButton, RailScroller), "the focused app to scroll into view", 3000);
            Require(RailApps().All(button => button.FocusVisualStyle is not null &&
                !string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(button))),
                "A compact rail button lost its name or focus ring.");

            Width = 960;
            Height = 700;
            UpdateLayout();
            await WaitUntilAsync(() => _railPlan is { Columns: 1, ButtonHeight: 40 } && RailScroller.ScrollableHeight <= 0,
                "the normal rail to return", 3000);
            Require(!RailScrollUpButton.IsVisible && !RailScrollDownButton.IsVisible, "Scroll hints stayed on a full rail.");
        }
        finally
        {
            Width = width;
            Height = height;
            UpdateLayout();
        }
    }

    // Narrow Web chrome: the address gets the room, hidden commands and tabs stay reachable.
    private async Task VerifyNarrowBrowserSelfTest()
    {
        double width = Width;
        try
        {
            await OpenSelfTestTabsAsync(4, load: false);
            Width = 330;
            UpdateLayout();
            await WaitUntilAsync(() => BrowserTabListButton.IsVisible, "the tab list command in a narrow window", 3000);
            await WaitUntilAsync(() => !BrowserForwardButton.IsVisible && !BrowserReloadButton.IsVisible,
                "Forward and Reload to move into the tools menu", 3000);
            Require(BrowserForwardMenuItem.Visibility == Visibility.Visible && BrowserReloadMenuItem.Visibility == Visibility.Visible,
                "A narrow toolbar dropped Forward or Reload altogether.");
            UpdateLayout();
            Require(BrowserAddressBox.ActualWidth >= 150, $"The address bar is only {BrowserAddressBox.ActualWidth:0} DIP wide.");
            Require(FullyInside(BrowserNewTabButton, BrowserTabRow) && FullyInside(BrowserQuickButton, BrowserSurfaceGrid),
                "New tab or Web tools left the window.");

            int count = _browserTabs.Count;
            WpfMenuItem[] items = BuildBrowserTabListMenu().Items.OfType<WpfMenuItem>().ToArray();
            Require(items.Length == count + 2 && items.Take(count).Count(item => item.IsChecked) == 1,
                $"The tab list does not show every tab once (items={items.Length}, tabs={count}).");
            items[0].RaiseEvent(new RoutedEventArgs(WpfMenuItem.ClickEvent));
            await WaitUntilAsync(() => _activeBrowserTab == _browserTabs[0], "the tab chosen from the list", 3000);
            Require(_browserTabs.Count == count, "Choosing from the tab list closed a tab.");

            Width = 1000;
            UpdateLayout();
            await WaitUntilAsync(() => BrowserForwardButton.IsVisible && BrowserForwardMenuItem.Visibility == Visibility.Collapsed,
                "the wide toolbar to return", 3000);
        }
        finally
        {
            Width = width;
            UpdateLayout();
        }
    }

    // Shortcuts can be added, changed, reordered and removed; nothing creates a view or needs the network.
    private async Task VerifyShortcutsSelfTest()
    {
        await SwitchToSiteAsync(MiniSite.Web);
        UpdateBrowserNewTabOverlay();
        string[] Names() => CurrentShortcuts().Select(entry => entry.Name).ToArray();
        string[] defaults = { "ChatGPT", "Gemini", "Gmail", "GitHub", "Figma" };
        Require(_settings.BrowserShortcuts is null && Names().SequenceEqual(defaults) &&
            BrowserShortcutPanel.Children.Count == defaults.Length + 1, "The default shortcuts changed.");
        Require(BrowserShortcutPanel.Children.OfType<WpfButton>().All(tile => tile.FocusVisualStyle is not null &&
            !string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetName(tile))),
            "A shortcut tile has no name or focus ring.");

        _shortcutPrompt = _ => new BrowserShortcutEntry { Name = "Docs", Url = "https://docs.example.com/" };
        PromptForShortcut(null);
        MoveShortcut(5, -1);
        Require(Names().SequenceEqual(new[] { "ChatGPT", "Gemini", "Gmail", "GitHub", "Docs", "Figma" }),
            "Adding or moving a shortcut failed: " + string.Join(", ", Names()));
        _shortcutPrompt = existing => new BrowserShortcutEntry { Name = existing!.Name + " 2", Url = existing.Url };
        PromptForShortcut(4);
        RemoveShortcut(0);
        Require(Names().SequenceEqual(new[] { "Gemini", "Gmail", "GitHub", "Docs 2", "Figma" }) && NoticeBar.IsVisible,
            "Editing or removing a shortcut failed: " + string.Join(", ", Names()));
        NoticeActionButton_Click(NoticeActionButton, new RoutedEventArgs());
        await WaitUntilAsync(() => Names().FirstOrDefault() == "ChatGPT", "Undo to bring the shortcut back", 3000);
        Require(BrowserQuickButton.ContextMenu!.Items.OfType<WpfMenuItem>()
            .Count(item => item.Tag is string url && url.StartsWith("https://", StringComparison.Ordinal)) == Names().Length,
            "The tools menu does not list the same shortcuts.");
        while (CurrentShortcuts().Count > 0)
            RemoveShortcut(0);
        Require(_settings.BrowserShortcuts is { Count: 0 } && BrowserShortcutPanel.Children.Count == 2,
            "An emptied list must stay empty and offer Add and Defaults.");
        RestoreDefaultShortcuts();
        Require(_settings.BrowserShortcuts is null && Names().SequenceEqual(defaults), "Restoring the defaults failed.");

        var dialog = new BrowserShortcutDialog(this, null);
        foreach (string bad in new[] { "", "javascript:alert(1)", "file:///c:/x", "mailto:a@example.com", "two words.com",
            "https://user:secret@example.com/" })
        {
            dialog.AddressBox.Text = bad;
            Require(!dialog.TrySubmit() && dialog.Result is null, $"The shortcut dialog accepted '{bad}'.");
        }
        dialog.NameBox.Text = " ";
        dialog.AddressBox.Text = "example.com/start";
        Require(dialog.TrySubmit() && dialog.Result is { Name: "example.com", Url: "https://example.com/start" },
            "A bare address was not completed.");
        dialog.Close();
        Require(_browserTabs.All(tab => !tab.Initialized), "Editing shortcuts created a WebView.");
        _shortcutPrompt = null;
    }

    // The star saves the open page under its live address; the list, the suggestions and Undo follow.
    private async Task VerifyBookmarksSelfTest()
    {
        await SwitchToSiteAsync(MiniSite.Web);
        UpdateBrowserNewTabOverlay();
        Require(_bookmarkPanel is not null && _bookmarkList!.Children.Count == 0, "The new tab page has no place for bookmarks.");
        BrowserTabState tab = await AddBrowserTabAsync(_selfTestServer!.Url("hello"), activate: true)
            ?? throw new InvalidOperationException("The tab was not created.");
        await WaitForPageAsync(tab);
        string page = tab.WebView.CoreWebView2.Source;
        Require(BrowserAddressBox.Text == page && _bookmarkStar is { IsVisible: true } && tab.WebView.CoreWebView2.Settings.IsPasswordAutosaveEnabled,
            $"The address bar shows '{BrowserAddressBox.Text}' for {page}, or a setting is missing.");

        // A page that changes its address without loading.
        BrowserReloadButton.Focus();
        await tab.WebView.CoreWebView2.ExecuteScriptAsync("history.pushState(null,'','/hello?lesson=5')");
        await WaitUntilAsync(() => BrowserAddressBox.Text.EndsWith("/hello?lesson=5", StringComparison.Ordinal) && tab.Url == BrowserAddressBox.Text,
            "the address bar to follow the page", 5000);
        UseBookmarkStar();
        string lesson = tab.Url;
        Require(_settings.BrowserBookmarks.Single().Url == lesson && NoticeBar.IsVisible, "The star did not save the open page.");

        _bookmarkPrompt = existing => new BrowserShortcutEntry { Name = "Bài N5 đầu tiên", Url = existing!.Url };
        PromptForBookmark(_settings.BrowserBookmarks[0]);
        _bookmarkPrompt = _ => new BrowserShortcutEntry { Name = "Other", Url = "https://example.com/other" };
        PromptForBookmark(null);
        PromptForBookmark(null);
        Require(_settings.BrowserBookmarks.Select(entry => entry.Name).SequenceEqual(new[] { "Other", "Bài N5 đầu tiên" }) &&
            _bookmarkList!.Children.Count == 2, "Renaming, adding, or adding twice went wrong.");
        Require(AddressSuggestions("n5 bài", 6).First() is { Title: "★ Bài N5 đầu tiên" } first && first.Url == lesson &&
            AddressSuggestions("lesson=5", 6).Count(entry => entry.Url == lesson) == 1, "A bookmark is not offered once and first in the address bar.");

        RemoveBookmark(_settings.BrowserBookmarks[1]);
        Require(_settings.BrowserBookmarks.Count == 1, "The bookmark was not removed.");
        NoticeActionButton_Click(NoticeActionButton, new RoutedEventArgs());
        await WaitUntilAsync(() => _settings.BrowserBookmarks.Count == 2 && _settings.BrowserBookmarks[1].Url == lesson, "Undo to bring the bookmark back", 3000);
        List<BrowserShortcutEntry> cleaned = BrowserBookmarks.Normalize(new() { new() { Name = "a", Url = "javascript:alert(1)" }, null!,
            new() { Name = "", Url = "https://example.com/x" }, new() { Name = "again", Url = "https://example.com/x" } });
        Require(cleaned.Count == 1 && cleaned[0].Name == "example.com", "Damaged bookmarks are not cleaned when loading.");

        SetPasswordSaving(false);
        Require(!tab.WebView.CoreWebView2.Settings.IsPasswordAutosaveEnabled, "Password saving stays on in an open page.");
    }

    // Saved shortcuts survive loading; unusable entries are dropped without touching other settings.
    private Task VerifyShortcutSettingsSelfTest()
    {
        string directory = Path.Combine(Path.GetTempPath(), "WorkChatShortcuts-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            AppSettings Read(string json)
            {
                string path = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".json");
                File.WriteAllText(path, json);
                SettingsStore store = AppSettings.CreateStore(path, _ => { });
                AppSettings loaded = AppSettings.Load(store);
                store.Complete(TimeSpan.FromSeconds(2));
                return loaded;
            }
            AppSettings old = Read("{\"SettingsVersion\":2253,\"WebZoom\":1.25}");
            Require(old.BrowserShortcuts is null && !old.BrowserRecentHidden && old.WebZoom == 1.25 && !old.IsSavingPaused,
                "Settings without shortcuts changed on load.");
            AppSettings mixed = Read("{\"SettingsVersion\":2253,\"AlwaysOnTop\":true,\"BrowserRecentHidden\":true," +
                "\"BrowserShortcuts\":[null,{\"Name\":\"A\",\"Url\":\"https://a.example/\"}," +
                "{\"Name\":\"B\",\"Url\":\"javascript:alert(1)\"},{\"Name\":null,\"Url\":\"https://c.example/\"}]}");
            Require(mixed.AlwaysOnTop && mixed.BrowserRecentHidden && !mixed.IsSavingPaused &&
                mixed.BrowserShortcuts is [{ Name: "A", Url: "https://a.example/" }],
                "Unusable shortcut entries were not dropped cleanly.");
            Require(Read("{\"SettingsVersion\":2253,\"BrowserShortcuts\":[]}").BrowserShortcuts is { Count: 0 },
                "An empty shortcut list turned back into the defaults.");
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); } catch (IOException) { }
        }
        return Task.CompletedTask;
    }

    // Animates only while the overlay can be seen, and not at all when Windows animations are off.
    private async Task VerifyLoadingMotionSelfTest()
    {
        bool expected = SystemParameters.ClientAreaAnimation;
        LoadingOverlay.Visibility = Visibility.Visible;
        await WaitUntilAsync(() => _loadingMotionRunning == expected, "the loading motion to follow the Windows setting", 3000);
        await ChangeWindowStateAsync(WindowState.Minimized);
        Require(!_loadingMotionRunning, "The loading motion kept running in a minimised window.");
        await ChangeWindowStateAsync(WindowState.Normal);
        Require(_loadingMotionRunning == expected, "The loading motion did not resume.");
        Hide();
        await WaitUntilAsync(() => !_loadingMotionRunning, "the loading motion to stop while hidden", 3000);
        Show();
        LoadingOverlay.Visibility = Visibility.Collapsed;
        await WaitUntilAsync(() => !_loadingMotionRunning, "the loading motion to stop", 3000);
        Require(!LoadingDots.Children.OfType<System.Windows.Shapes.Rectangle>().Any(dot => dot.HasAnimatedProperties),
            "A loading animation is still attached.");
    }

    // An app that cannot load says why and offers a retry; the line goes away once it loads.
    private async Task VerifyLoadFailureNoticeSelfTest()
    {
        using var server = new SelfTestWebServer();
        string unreachable = "http://127.0.0.1:1/closed";
        _initialSiteUrls[MiniSite.Messenger] = unreachable;
        await SwitchToSiteAsync(MiniSite.Messenger);
        await WaitUntilAsync(() => NoticeBar.IsVisible && NoticeText.Text.StartsWith("Messenger could not load", StringComparison.Ordinal),
            "a failed app view to explain itself", 15000);
        Require(NoticeActionButton.IsVisible && Equals(NoticeActionButton.Content, "Retry"), "The failure offers no retry.");
        MessengerWebView.CoreWebView2.Navigate(server.Url("recovered"));
        await WaitUntilAsync(() => !NoticeBar.IsVisible && _siteHealth[MiniSite.Messenger].State == "Ready",
            "the failure line to clear after a successful load", 15000);
    }
}
