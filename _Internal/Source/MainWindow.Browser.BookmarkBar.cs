using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using WpfButton = System.Windows.Controls.Button;
using WpfContextMenu = System.Windows.Controls.ContextMenu;
using WpfMenuItem = System.Windows.Controls.MenuItem;

namespace WorkChatMini;

// The bookmarks under the address bar. What does not fit is in the list at the right end.
public partial class MainWindow
{
    private Border? _bookmarkBar;
    private StackPanel? _bookmarkBarItems;
    private WpfButton? _bookmarkMore;
    private StripReorder? _bookmarkDrag;

    private bool BookmarkBarShown => _settings.BookmarkBarVisible && _settings.BrowserBookmarks.Count > 0;

    private void EnsureBookmarkBar()
    {
        if (_bookmarkBar is not null)
            return;
        _bookmarkBarItems = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Background = System.Windows.Media.Brushes.Transparent };
        _bookmarkDrag = new StripReorder(_bookmarkBarItems, BookmarkMoved, _ => _settings.Save());
        _bookmarkMore = new WpfButton
        {
            Style = (Style)FindResource("BrowserChromeButtonStyle"), Width = 28, Height = 26, ToolTip = "More bookmarks",
            Content = SymbolText("\uE712", 13, "ShellMutedBrush"), Visibility = Visibility.Collapsed
        };
        AutomationProperties.SetName(_bookmarkMore, "More bookmarks");
        _bookmarkMore.Click += (_, _) => OpenContextMenuFrom(_bookmarkMore, BuildHiddenBookmarksMenu());
        DockPanel.SetDock(_bookmarkMore, Dock.Right);
        var row = new DockPanel();
        row.Children.Add(_bookmarkMore);
        row.Children.Add(_bookmarkBarItems);
        var menu = new WpfContextMenu { Style = (Style)FindResource("DarkContextMenuStyle") };
        menu.Items.Add(BrowserMenuItem("Add bookmark…", () => PromptForBookmark(null)));
        menu.Items.Add(BrowserMenuItem("Hide bookmarks bar", ToggleBookmarkBar));
        _bookmarkBar = new Border
        {
            Background = ThemeBrush("ShellSurfaceBrush"), BorderBrush = ThemeBrush("ShellLineBrush"), BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(8, 2, 8, 3), Child = row, ContextMenu = menu
        };
        AutomationProperties.SetName(_bookmarkBar, "Bookmarks bar");
        _bookmarkBar.SizeChanged += (_, e) => { if (e.WidthChanged) ArrangeBookmarkBar(); };
        Grid.SetRow(_bookmarkBar, 2);
        BrowserSurfaceGrid.Children.Add(_bookmarkBar);
        RefreshBookmarkBar();
    }

    private void BookmarkMoved(int from, int to)
    {
        List<BrowserShortcutEntry> all = _settings.BrowserBookmarks;
        BrowserShortcutEntry moved = all[from];
        all.RemoveAt(from);
        all.Insert(to, moved);
    }

    private void RefreshBookmarkBar()
    {
        if (_bookmarkBar is null || _bookmarkDrag is { Dragging: true })
            return;
        _bookmarkBarItems!.Children.Clear();
        foreach (BrowserShortcutEntry bookmark in _settings.BrowserBookmarks)
            _bookmarkBarItems.Children.Add(CreateBookmarkButton(bookmark));
        _bookmarkBar.Visibility = BookmarkBarShown ? Visibility.Visible : Visibility.Collapsed;
        if (_bookmarkPanel is not null)
            _bookmarkPanel.Visibility = BookmarkBarShown || _activeBrowserTab is { Private: true } ? Visibility.Collapsed : Visibility.Visible;
        ArrangeBookmarkBar();
    }

    private WpfButton CreateBookmarkButton(BrowserShortcutEntry bookmark)
    {
        FrameworkElement icon = SmallSiteIcon(bookmark.Url);
        icon.Margin = new Thickness(0, 0, 6, 0);
        icon.VerticalAlignment = System.Windows.VerticalAlignment.Center;
        var content = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        content.Children.Add(icon);
        content.Children.Add(new TextBlock
        {
            Text = bookmark.Name, MaxWidth = 150, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = System.Windows.VerticalAlignment.Center
        });
        var button = new WpfButton
        {
            Style = (Style)FindResource("BrowserTextButtonStyle"), Content = content, Height = 26, Padding = new Thickness(7, 0, 8, 0),
            Margin = new Thickness(0, 0, 2, 0), Foreground = ThemeBrush("ShellTextBrush"), Tag = bookmark,
            ToolTip = $"{bookmark.Name}\n{bookmark.Url}", ContextMenu = BuildBookmarkMenu(bookmark, open: true)
        };
        AutomationProperties.SetName(button, bookmark.Name);
        button.Click += (_, _) => OpenBookmark(bookmark, newTab: Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
        button.MouseDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Middle) return;
            e.Handled = true;
            OpenBookmark(bookmark, newTab: true);
        };
        button.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Delete) return;
            e.Handled = true;
            RemoveBookmark(bookmark);
        };
        return button;
    }

    // Ctrl or the middle button opens it behind the current page, as in other browsers.
    private void OpenBookmark(BrowserShortcutEntry bookmark, bool newTab) => _ = RunBrowserUiActionAsync(
        async () =>
        {
            if (!newTab)
                await NavigateActiveBrowserTabAsync(bookmark.Url);
            else if (await AddBrowserTabAsync(bookmark.Url, activate: false, isPrivate: _activeBrowserTab is { Private: true }, after: _activeBrowserTab) is { } tab)
                await EnsureBrowserTabInitializedAsync(tab);
        }, "bookmark-open");

    private void ArrangeBookmarkBar()
    {
        if (_bookmarkBar is not { IsVisible: true } || _bookmarkBar.ActualWidth <= 0)
            return;
        double room = _bookmarkBar.ActualWidth - 16;
        double[] widths = _bookmarkBarItems!.Children.OfType<WpfButton>().Select(button =>
        {
            button.Visibility = Visibility.Visible;
            button.Measure(new System.Windows.Size(double.PositiveInfinity, 30));
            return button.DesiredSize.Width;
        }).ToArray();
        bool more = widths.Sum() > room;
        if (more)
            room -= 28;
        for (int i = 0; i < widths.Length; i++)
        {
            room -= widths[i];
            // From the first that does not fit on, so that the order stays readable.
            if (room < 0)
                _bookmarkBarItems.Children[i].Visibility = Visibility.Collapsed;
        }
        _bookmarkMore!.Visibility = more ? Visibility.Visible : Visibility.Collapsed;
    }

    private WpfContextMenu BuildHiddenBookmarksMenu()
    {
        var menu = new WpfContextMenu { Style = (Style)FindResource("DarkContextMenuStyle"), MaxHeight = 480 };
        foreach (WpfButton button in _bookmarkBarItems!.Children.OfType<WpfButton>().Where(button => button.Visibility != Visibility.Visible))
            if (button.Tag is BrowserShortcutEntry bookmark)
                menu.Items.Add(BookmarkMenuItem(bookmark));
        return menu;
    }

    private WpfMenuItem BookmarkMenuItem(BrowserShortcutEntry bookmark)
    {
        WpfMenuItem item = BrowserMenuItem(bookmark.Name, () => OpenBookmark(bookmark, newTab: Keyboard.Modifiers.HasFlag(ModifierKeys.Control)));
        item.ToolTip = bookmark.Url;
        item.Tag = bookmark.Url;
        return item;
    }

    private void ToggleBookmarkBar()
    {
        _settings.BookmarkBarVisible = !_settings.BookmarkBarVisible;
        _settings.Save();
        RefreshBookmarkBar();
    }
}
