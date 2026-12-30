using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WpfContextMenu = System.Windows.Controls.ContextMenu;
using WpfMenuItem = System.Windows.Controls.MenuItem;

namespace WorkChatMini;

// How the Web tab strip and toolbar use the width they have.
public partial class MainWindow
{
    private void BrowserTabRow_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged)
            ArrangeBrowserTabs();
    }

    // Tab widths depend only on the row width and the tab count, never on what is scrolled into view.
    private void ArrangeBrowserTabs()
    {
        // Measured on the frame around the row: a row with a wide strip does not get narrower by itself.
        double width = BrowserTabRow.Parent is Border frame ? frame.ActualWidth - frame.Padding.Left - frame.Padding.Right : 0;
        if (width <= 0 || _browserTabs.Count == 0)
            return;
        BrowserStripPlan plan = WorkChatResponsiveLayout.BrowserStrip(width, _browserTabs.Count);
        foreach (BrowserTabState tab in _browserTabs)
        {
            if (tab.TabRoot is { } root)
                root.Width = tab == _activeBrowserTab ? plan.CurrentWidth : plan.OtherWidth;
        }
        // The strip ends where its tabs end, so New tab stands beside the last one.
        BrowserTabsScroller.MaxWidth = Math.Max(0, width - 34 - (plan.Overflow ? 34 : 0));
        BrowserTabListButton.Visibility = plan.Overflow ? Visibility.Visible : Visibility.Collapsed;
    }

    private StripReorder? _browserTabDrag;

    private void EnsureBrowserTabDrag() => _browserTabDrag ??= new StripReorder(BrowserTabsPanel, BrowserTabMoved,
        root =>
        {
            // The dragged tab is the one that is wanted.
            if (root.Tag is BrowserTabState { Closing: false } tab && tab != _activeBrowserTab)
                _ = RunBrowserUiActionAsync(() => ActivateBrowserTabAsync(tab), $"drag-tab-{tab.Id}");
        },
        BrowserTabsScroller,
        pressed => !_browserTabs.Any(tab => tab.PinButton?.IsAncestorOf(pressed) == true || tab.CloseButton?.IsAncestorOf(pressed) == true));

    // The strip has already moved its element.
    private void BrowserTabMoved(int from, int to)
    {
        BrowserTabState moved = _browserTabs[from];
        _browserTabs.RemoveAt(from);
        _browserTabs.Insert(to, moved);
        QueuePersistBrowserTabs();
    }

    private void MoveBrowserTab(BrowserTabState tab, int step)
    {
        int from = _browserTabs.IndexOf(tab), to = from + step;
        if (from < 0 || to < 0 || to >= _browserTabs.Count)
            return;
        BrowserTabMoved(from, to);
        UpdateBrowserTabStrip();
    }

    private void BrowserTabsScroller_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (BrowserTabsScroller.ScrollableWidth <= 0)
            return;
        BrowserTabsScroller.ScrollToHorizontalOffset(BrowserTabsScroller.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    private void BrowserTabListButton_Click(object sender, RoutedEventArgs e) =>
        OpenContextMenuFrom(BrowserTabListButton, BuildBrowserTabListMenu());

    // Every tab by name, including those scrolled out of the strip.
    private WpfContextMenu BuildBrowserTabListMenu()
    {
        var menu = new WpfContextMenu { Style = (Style)FindResource("DarkContextMenuStyle") };
        foreach (BrowserTabState tab in _browserTabs)
        {
            BrowserTabState target = tab;
            string title = string.IsNullOrWhiteSpace(tab.Title) ? "New tab" : tab.Title.Trim();
            WpfMenuItem item = BrowserMenuItem(tab.Pinned ? $"{title}  (pinned)" : title,
                () => _ = RunBrowserUiActionAsync(() => ActivateBrowserTabAsync(target), $"list-tab-{target.Id}"));
            item.IsChecked = tab == _activeBrowserTab;
            menu.Items.Add(item);
        }
        if (_activeBrowserTab is { } current)
        {
            menu.Items.Add(new Separator());
            WpfMenuItem pin = BrowserMenuItem(current.Pinned ? "Unpin current tab" : "Pin current tab",
                () => ToggleBrowserTabPin(current));
            pin.IsEnabled = current.Pinned || _browserTabs.Count(tab => tab.Pinned) < MaxPinnedBrowserTabs;
            menu.Items.Add(pin);
            menu.Items.Add(BrowserMenuItem("Close current tab",
                () => _ = RunBrowserUiActionAsync(() => CloseBrowserTabAsync(current), $"list-close-{current.Id}")));
        }
        return menu;
    }

    // Page titles and shortcut names are shown as written: an underscore is not an access key.
    private WpfMenuItem BrowserMenuItem(string text, Action action, string keys = "")
    {
        FrameworkElement header = new TextBlock { Text = text, MaxWidth = 280, TextTrimming = TextTrimming.CharacterEllipsis };
        if (keys.Length > 0)
        {
            var hint = new TextBlock { Text = keys, Foreground = ThemeBrush("ShellMutedBrush"), Margin = new Thickness(24, 0, -16, 0) };
            DockPanel.SetDock(hint, Dock.Right);
            var row = new DockPanel();
            row.Children.Add(hint);
            row.Children.Add(header);
            header = row;
        }
        var item = new WpfMenuItem
        {
            Header = header,
            Style = (Style)FindResource("DarkMenuItemStyle")
        };
        System.Windows.Automation.AutomationProperties.SetName(item, text);
        item.Click += (_, _) => action();
        return item;
    }

    private void BrowserToolbar_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged)
            UpdateBrowserToolbarLayout(e.NewSize.Width);
    }

    // In a narrow window Forward and Reload move into the tools menu and the address gets the room.
    private void UpdateBrowserToolbarLayout(double width)
    {
        bool compact = WorkChatResponsiveLayout.UseCompactBrowserBar(width);
        BrowserForwardButton.Visibility = BrowserReloadButton.Visibility =
            compact ? Visibility.Collapsed : Visibility.Visible;
        _compactBrowserBar = compact;
        BrowserBackButton.Width = BrowserQuickButton.Width = compact ? 30 : 34;
        BrowserToolbar.Padding = new Thickness(compact ? 6 : 8, 5, compact ? 6 : 8, 5);
    }

    // An address that is not being edited reads from its start, where the host is.
    private void BrowserAddressBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is WpfContextMenu or WpfMenuItem)
            return;
        BrowserAddressBox.Select(0, 0);
        BrowserAddressBox.ScrollToHome();
    }
}
