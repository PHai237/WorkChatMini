using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using WpfButton = System.Windows.Controls.Button;
using WpfContextMenu = System.Windows.Controls.ContextMenu;

namespace WorkChatMini;

// Rules for saved pages. They live in the settings file, newest first.
internal static class BrowserBookmarks
{
    internal const int MaxCount = 300, MaxNameLength = 120;

    internal static List<BrowserShortcutEntry> Normalize(List<BrowserShortcutEntry>? saved) => (saved ?? new())
        .Select(entry => entry is null ? null : Create(entry.Name, entry.Url))
        .OfType<BrowserShortcutEntry>()
        .DistinctBy(entry => entry.Url, StringComparer.Ordinal)
        .Take(MaxCount)
        .ToList();

    internal static BrowserShortcutEntry? Create(string? name, string? address) =>
        !BrowserShortcuts.TryAddress(address, out string url) ? null : new BrowserShortcutEntry
        {
            Url = url,
            Name = BrowserShortcuts.TryName(name, out string given, MaxNameLength) ? given : new Uri(url).Host
        };

    // Every word must appear in the name or the address.
    internal static IEnumerable<BrowserShortcutEntry> Search(IEnumerable<BrowserShortcutEntry> bookmarks, string query)
    {
        string[] words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0 ? Enumerable.Empty<BrowserShortcutEntry>() : bookmarks.Where(entry => words.All(word =>
            entry.Name.Contains(word, StringComparison.CurrentCultureIgnoreCase) || entry.Url.Contains(word, StringComparison.OrdinalIgnoreCase)));
    }
}

// The star in the address bar saves the open page; the new tab page lists what was saved.
public partial class MainWindow
{
    private WpfButton? _bookmarkStar;
    private StackPanel? _bookmarkPanel;
    private StackPanel? _bookmarkList;
    // Replaced by the self-test, which cannot answer a modal dialog.
    private Func<BrowserShortcutEntry?, BrowserShortcutEntry?>? _bookmarkPrompt;

    private string? CurrentPageAddress => _activeBrowserTab is { IsBlank: false } tab &&
        BrowserShortcuts.TryAddress(DisplayAddressForTab(tab), out string url) ? url : null;

    private int BookmarkIndex(string? url) => url is null ? -1
        : _settings.BrowserBookmarks.FindIndex(entry => string.Equals(entry.Url, url, StringComparison.Ordinal));

    private void RefreshBookmarkStar()
    {
        if (_bookmarkStar is null)
        {
            _bookmarkStar = new WpfButton
            {
                Style = (Style)FindResource("BrowserChromeButtonStyle"), Width = 30, Height = 28, Margin = new Thickness(0, 0, 1, 0),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = System.Windows.VerticalAlignment.Center
            };
            _bookmarkStar.Click += (_, _) => UseBookmarkStar();
            ((Grid)BrowserAddressBox.Parent).Children.Add(_bookmarkStar);
        }
        string? url = CurrentPageAddress;
        bool saved = BookmarkIndex(url) >= 0;
        _bookmarkStar.Visibility = url is null ? Visibility.Collapsed : Visibility.Visible;
        BrowserAddressBox.Margin = new Thickness(0, 0, url is null ? 0 : 31, 0);
        _bookmarkStar.Content = SymbolText(saved ? "\uE735" : "\uE734", 13, saved ? "ShellAccentBrush" : "ShellMutedBrush");
        string hint = saved ? "Bookmark options" : "Bookmark this page";
        _bookmarkStar.ToolTip = hint;
        AutomationProperties.SetName(_bookmarkStar, hint);
    }

    private void UseBookmarkStar()
    {
        if (CurrentPageAddress is not { } url || _bookmarkStar is null)
            return;
        int index = BookmarkIndex(url);
        if (index >= 0)
        {
            OpenContextMenuFrom(_bookmarkStar, BuildBookmarkMenu(_settings.BrowserBookmarks[index], open: false));
            return;
        }
        if (BrowserBookmarks.Create(_activeBrowserTab!.Title, url) is { } bookmark && AddBookmark(bookmark))
            ShowNotice("Bookmarked.", "Rename", () => { PromptForBookmark(bookmark); return Task.CompletedTask; });
    }

    private bool AddBookmark(BrowserShortcutEntry bookmark)
    {
        List<BrowserShortcutEntry> all = _settings.BrowserBookmarks;
        all.RemoveAll(entry => string.Equals(entry.Url, bookmark.Url, StringComparison.Ordinal));
        if (all.Count >= BrowserBookmarks.MaxCount)
        {
            ShowNotice($"There is room for {BrowserBookmarks.MaxCount} bookmarks. Remove one first.");
            return false;
        }
        all.Insert(0, bookmark);
        SaveBookmarks();
        return true;
    }

    private void PromptForBookmark(BrowserShortcutEntry? existing)
    {
        BrowserShortcutEntry? result;
        if (_bookmarkPrompt is not null)
            result = _bookmarkPrompt(existing);
        else
        {
            var dialog = new BrowserShortcutDialog(this, existing, "bookmark", BrowserBookmarks.MaxNameLength);
            result = dialog.ShowDialog() == true ? dialog.Result : null;
        }
        if (result is null)
            return;
        List<BrowserShortcutEntry> all = _settings.BrowserBookmarks;
        int index = existing is null ? -1 : all.FindIndex(entry => entry.Url == existing.Url);
        if (index < 0)
        {
            AddBookmark(result);
            return;
        }
        all[index] = result;
        _settings.BrowserBookmarks = BrowserBookmarks.Normalize(all);
        SaveBookmarks();
    }

    // No question first, but the removal can be taken back.
    private void RemoveBookmark(BrowserShortcutEntry bookmark)
    {
        int index = BookmarkIndex(bookmark.Url);
        if (index < 0)
            return;
        _settings.BrowserBookmarks.RemoveAt(index);
        SaveBookmarks();
        ShowNotice("Bookmark removed.", "Undo", () =>
        {
            if (BookmarkIndex(bookmark.Url) < 0)
                _settings.BrowserBookmarks.Insert(Math.Min(index, _settings.BrowserBookmarks.Count), bookmark);
            SaveBookmarks();
            return Task.CompletedTask;
        });
    }

    private void SaveBookmarks()
    {
        _settings.Save();
        RefreshBookmarkStar();
        RefreshBookmarkList();
        RefreshBookmarkBar();
        FetchMissingSiteIcons();
    }

    private WpfContextMenu BuildBookmarkMenu(BrowserShortcutEntry bookmark, bool open)
    {
        var menu = new WpfContextMenu { Style = (Style)FindResource("DarkContextMenuStyle") };
        if (open)
        {
            menu.Items.Add(BrowserMenuItem("Open", () => OpenBookmark(bookmark, newTab: false)));
            menu.Items.Add(BrowserMenuItem("Open in new tab", () => OpenBookmark(bookmark, newTab: true)));
            menu.Items.Add(BrowserMenuItem("Open in private tab", () => _ = RunBrowserUiActionAsync(() => OpenPrivateTabAsync(bookmark.Url), "bookmark-private")));
            menu.Items.Add(new Separator());
        }
        menu.Items.Add(BrowserMenuItem("Edit…", () => PromptForBookmark(bookmark)));
        menu.Items.Add(BrowserMenuItem("Remove", () => RemoveBookmark(bookmark)));
        return menu;
    }

    // Between the shortcuts and the recent pages.
    private void RefreshBookmarkList()
    {
        if (_bookmarkPanel is null)
        {
            var add = new WpfButton { Content = "Add", Style = (Style)FindResource("BrowserTextButtonStyle"), ToolTip = "Paste an address to bookmark" };
            AutomationProperties.SetName(add, "Add bookmark");
            add.Click += (_, _) => PromptForBookmark(null);
            DockPanel.SetDock(add, Dock.Right);
            var title = new TextBlock
            {
                Text = "Bookmarks", FontSize = SettingsSize("TextCaptionSize"), FontWeight = FontWeights.SemiBold,
                Foreground = ThemeBrush("ShellMutedBrush"), VerticalAlignment = System.Windows.VerticalAlignment.Center
            };
            AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
            var head = new DockPanel { Margin = new Thickness(4, 0, 4, 4) };
            head.Children.Add(add);
            head.Children.Add(title);
            _bookmarkList = new StackPanel();
            _bookmarkPanel = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
            _bookmarkPanel.Children.Add(head);
            _bookmarkPanel.Children.Add(_bookmarkList);
            BrowserNewTabContent.Children.Insert(BrowserNewTabContent.Children.IndexOf(BrowserRecentPanel), _bookmarkPanel);
        }
        _bookmarkList!.Children.Clear();
        foreach (BrowserShortcutEntry bookmark in _settings.BrowserBookmarks)
        {
            WpfButton row = CreateBrowserPageRow(new BrowserHistoryEntry { Url = bookmark.Url, Title = bookmark.Name });
            row.ToolTip = $"{bookmark.Url}\nRight-click to edit";
            row.ContextMenu = BuildBookmarkMenu(bookmark, open: true);
            row.Click += BrowserNewTabQuickLink_Click;
            row.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Delete) return;
                e.Handled = true;
                RemoveBookmark(bookmark);
            };
            _bookmarkList.Children.Add(row);
        }
    }

    // Bookmarks come first in the address suggestions, then history without the same pages.
    private List<BrowserHistoryEntry> AddressSuggestions(string query, int limit)
    {
        List<BrowserHistoryEntry> found = BrowserBookmarks.Search(_settings.BrowserBookmarks, query).Take(limit / 2)
            .Select(entry => new BrowserHistoryEntry { Url = entry.Url, Title = $"★ {entry.Name}" }).ToList();
        found.AddRange((_browserHistory?.Search(query, limit) ?? Array.Empty<BrowserHistoryEntry>())
            .Where(entry => found.All(bookmark => !string.Equals(bookmark.Url, entry.Url, StringComparison.Ordinal))));
        return found.Take(limit).ToList();
    }
}
