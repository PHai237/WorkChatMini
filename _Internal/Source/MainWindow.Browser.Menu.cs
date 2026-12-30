using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using WpfButton = System.Windows.Controls.Button;
using WpfContextMenu = System.Windows.Controls.ContextMenu;
using WpfMenuItem = System.Windows.Controls.MenuItem;

namespace WorkChatMini;

// The menu at the end of the toolbar and the menu of one tab, in the order people know from other browsers.
public partial class MainWindow
{
    private static readonly double[] ZoomSteps = { 0.5, 0.67, 0.8, 0.9, 1.0, 1.1, 1.25, 1.5, 1.75, 2.0 };
    private bool _compactBrowserBar;

    private WpfContextMenu BuildBrowserMenu()
    {
        var menu = new WpfContextMenu { Style = (Style)FindResource("DarkContextMenuStyle"), MinWidth = 268 };
        void Add(string text, string keys, Action action, bool enabled = true)
        {
            WpfMenuItem item = BrowserMenuItem(text, action, keys);
            item.IsEnabled = enabled;
            menu.Items.Add(item);
        }
        // A narrow toolbar has no room for these two.
        if (_compactBrowserBar)
        {
            Add("Forward", "Alt+Right", () => BrowserForwardButton_Click(this, new RoutedEventArgs()), BrowserForwardButton.IsEnabled);
            Add("Reload", "Ctrl+R", () => BrowserReloadButton_Click(this, new RoutedEventArgs()), BrowserReloadButton.IsEnabled);
            menu.Items.Add(new Separator());
        }
        Add("New tab", "Ctrl+T", () => BrowserNewTabButton_Click(this, new RoutedEventArgs()));
        Add("New private tab", "Ctrl+Shift+N", () => _ = RunBrowserUiActionAsync(() => OpenPrivateTabAsync(), "menu-private-tab"));
        menu.Items.Add(new Separator());
        menu.Items.Add(BuildHistoryFolder());
        menu.Items.Add(BuildBookmarksFolder());
        Add("Downloads", "Ctrl+J", () => BrowserDownloadsMenuItem_Click(this, new RoutedEventArgs()));
        menu.Items.Add(new Separator());
        menu.Items.Add(BuildZoomRow(MiniSite.Web));
        bool page = _activeBrowserTab is { IsBlank: false };
        Add("Print…", "Ctrl+P", PrintBrowserPage, page);
        Add("Find on page", "Ctrl+F", () => BrowserFindMenuItem_Click(this, new RoutedEventArgs()), page);
        menu.Items.Add(new Separator());
        Add("Passwords", "", () => ShowBrowserSettings("passwords"));
        Add("Clear browsing data…", "", () => BrowserClearDataMenuItem_Click(this, new RoutedEventArgs()));
        Add("Settings", "Ctrl+,", () => ShowBrowserSettings("root"));
        return menu;
    }

    // Opened once the menu has closed, because a popup opened during that would be dismissed with it.
    private void ShowBrowserSettings(string page) => Dispatcher.BeginInvoke(new Action(() =>
    {
        if (_settingsFlyout is not { IsOpen: true })
            ToggleSettingsFlyout();
        ShowSettingsPage(page);
    }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);

    private WpfMenuItem BrowserMenuFolder(string text)
    {
        var folder = new WpfMenuItem { Header = text, Style = (Style)FindResource("DarkMenuFolderStyle") };
        AutomationProperties.SetName(folder, text);
        return folder;
    }

    private WpfMenuItem BuildHistoryFolder()
    {
        WpfMenuItem folder = BrowserMenuFolder("History");
        WpfMenuItem reopen = BrowserMenuItem("Reopen closed tab",
            () => _ = RunBrowserUiActionAsync(ReopenLastClosedBrowserTabAsync, "reopen-closed-tab"), "Ctrl+Shift+T");
        reopen.IsEnabled = _recentlyClosedBrowserTabs.Count > 0 && _browserTabs.Count < MaxBrowserTabs;
        folder.Items.Add(reopen);
        EnsureBrowserHistoryReady();
        IReadOnlyList<BrowserHistoryEntry> recent = _browserHistory?.Recent(12) ?? Array.Empty<BrowserHistoryEntry>();
        if (recent.Count > 0)
            folder.Items.Add(new Separator());
        foreach (BrowserHistoryEntry entry in recent)
        {
            var target = new BrowserShortcutEntry { Name = string.IsNullOrWhiteSpace(entry.Title) ? entry.Url : entry.Title, Url = entry.Url };
            folder.Items.Add(BookmarkMenuItem(target));
        }
        return folder;
    }

    private WpfMenuItem BuildBookmarksFolder()
    {
        WpfMenuItem folder = BrowserMenuFolder("Bookmarks");
        string? page = CurrentPageAddress;
        WpfMenuItem star = BrowserMenuItem("Bookmark this page", UseBookmarkStar, "Ctrl+D");
        star.IsEnabled = page is not null && BookmarkIndex(page) < 0;
        folder.Items.Add(star);
        folder.Items.Add(BrowserMenuItem("Add bookmark…", () => PromptForBookmark(null)));
        WpfMenuItem bar = BrowserMenuItem("Show bookmarks bar", ToggleBookmarkBar, "Ctrl+Shift+B");
        bar.IsChecked = _settings.BookmarkBarVisible;
        folder.Items.Add(bar);
        if (_settings.BrowserBookmarks.Count > 0)
            folder.Items.Add(new Separator());
        foreach (BrowserShortcutEntry bookmark in _settings.BrowserBookmarks)
            folder.Items.Add(BookmarkMenuItem(bookmark));
        return folder;
    }

    // Zoom stays open while it is being changed. The number itself goes back to the automatic size.
    private WpfMenuItem BuildZoomRow(MiniSite site)
    {
        var value = new WpfButton { Style = (Style)FindResource("BrowserTextButtonStyle"), Width = 52, Height = 26, Padding = new Thickness(0), ToolTip = "Reset zoom" };
        void Show()
        {
            value.Content = GetStoredZoom(site) is > 0 and var zoom ? $"{zoom * 100:0}%" : "Auto";
            AutomationProperties.SetName(value, $"Zoom {value.Content}, reset");
        }
        WpfButton Step(string glyph, string name, int direction)
        {
            var button = new WpfButton
            {
                Style = (Style)FindResource("BrowserChromeButtonStyle"), Width = 28, Height = 26, Content = SymbolText(glyph, 11, "ShellTextBrush"), ToolTip = name
            };
            AutomationProperties.SetName(button, name);
            button.Click += (_, e) =>
            {
                e.Handled = true;
                StepZoom(site, direction);
                Show();
            };
            return button;
        }
        value.Click += (_, e) =>
        {
            e.Handled = true;
            SetSiteZoom(site, site == MiniSite.Web ? 1.0 : 0);
            Show();
        };
        Show();
        var row = new DockPanel { MinWidth = 170 };
        var steps = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 0, -18, 0) };
        steps.Children.Add(Step("\uE738", "Zoom out", -1));
        steps.Children.Add(value);
        steps.Children.Add(Step("\uE710", "Zoom in", 1));
        DockPanel.SetDock(steps, Dock.Right);
        row.Children.Add(steps);
        row.Children.Add(new TextBlock { Text = "Zoom", VerticalAlignment = System.Windows.VerticalAlignment.Center });
        var item = new WpfMenuItem
        {
            Header = row, StaysOpenOnClick = true, Style = (Style)FindResource("DarkMenuItemStyle"), HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(item, "Zoom");
        return item;
    }

    private void StepZoom(MiniSite site, int direction)
    {
        // "Auto" starts from what is on screen.
        double current = GetStoredZoom(site) is > 0 and var zoom ? zoom : CalculateAutoZoom(site);
        SetSiteZoom(site, direction > 0 ? ZoomSteps.FirstOrDefault(step => step > current + 0.005, ZoomSteps[^1])
            : ZoomSteps.LastOrDefault(step => step < current - 0.005, ZoomSteps[0]));
    }

    private void SetSiteZoom(MiniSite site, double zoom)
    {
        SetStoredZoom(site, zoom);
        _settings.Save();
        AppLogger.Info("UI", $"Per-app zoom changed | site={site} | value={(zoom == 0 ? "Auto" : $"{zoom:P0}")}");
        if (site == _activeSite)
            ApplyResponsiveZoom("user-zoom");
        else if (site != MiniSite.Web && IsSiteInitialized(site))
            GetWebView(site).ZoomFactor = Math.Clamp(zoom > 0 ? zoom : CalculateAutoZoom(site), 0.5, 2.0);
    }

    private void PrintBrowserPage()
    {
        try { _activeBrowserTab?.WebView.CoreWebView2?.ShowPrintUI(); }
        catch (Exception ex) { AppLogger.Warn("BROWSER", $"Print dialog not opened | {ex.Message}"); }
    }

    private WpfContextMenu BuildTabMenu(BrowserTabState tab)
    {
        var menu = new WpfContextMenu { Style = (Style)FindResource("DarkContextMenuStyle") };
        int index = _browserTabs.IndexOf(tab);
        void Add(string text, string keys, Func<Task> action, bool enabled = true)
        {
            WpfMenuItem item = BrowserMenuItem(text, () => _ = RunBrowserUiActionAsync(action, "tab-menu"), keys);
            item.IsEnabled = enabled;
            menu.Items.Add(item);
        }
        Task Do(Action action) { action(); return Task.CompletedTask; }
        Add("New tab to the right", "", () => AddBrowserTabAsync("about:blank", isPrivate: tab.Private, after: tab));
        Add("Duplicate", "", () => AddBrowserTabAsync(tab.Url, isPrivate: tab.Private, after: tab), !tab.IsBlank);
        Add(tab.Pinned ? "Unpin" : "Pin, keep loaded", "", () => Do(() => ToggleBrowserTabPin(tab)),
            tab.Pinned || !tab.Private && _browserTabs.Count(item => item.Pinned) < MaxPinnedBrowserTabs);
        menu.Items.Add(new Separator());
        Add("Move left", "Ctrl+Shift+PgUp", () => Do(() => MoveBrowserTab(tab, -1)), index > 0);
        Add("Move right", "Ctrl+Shift+PgDn", () => Do(() => MoveBrowserTab(tab, 1)), index < _browserTabs.Count - 1);
        menu.Items.Add(new Separator());
        Add("Close", "Ctrl+W", () => CloseBrowserTabAsync(tab));
        Add("Close other tabs", "", () => CloseBrowserTabsAsync(tab, _browserTabs.Where(item => item != tab)), _browserTabs.Any(item => item != tab && !item.Pinned));
        Add("Close tabs to the right", "", () => CloseBrowserTabsAsync(tab, _browserTabs.Skip(index + 1)), _browserTabs.Skip(index + 1).Any(item => !item.Pinned));
        return menu;
    }

    // Pinned tabs stay, as in other browsers. The kept tab is shown first, so closing loads nothing on the way.
    private async Task CloseBrowserTabsAsync(BrowserTabState keep, IEnumerable<BrowserTabState> tabs)
    {
        BrowserTabState[] closing = tabs.Where(tab => !tab.Pinned && tab.ActiveDownloadCount == 0).ToArray();
        if (_activeBrowserTab is { } current && closing.Contains(current))
            await ActivateBrowserTabAsync(keep);
        foreach (BrowserTabState tab in closing)
            await CloseBrowserTabAsync(tab);
    }
}
