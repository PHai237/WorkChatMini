using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace WorkChatMini;

public partial class MainWindow
{
    private BrowserHistoryStore? _browserHistory;
    private Popup? _browserHistoryPopup;
    private StackPanel? _browserHistoryList;
    private readonly List<BrowserHistoryEntry> _browserHistoryVisibleEntries = new();
    private int _browserHistorySelection = -1;
    private bool _browserAddressInternalUpdate;

    private void EnsureBrowserHistoryReady()
    {
        _browserHistory ??= BrowserHistoryStore.Load();
        if (_browserHistoryPopup is not null)
            return;

        var list = new StackPanel { Orientation = System.Windows.Controls.Orientation.Vertical };
        var border = new Border
        {
            Background = ThemeBrush("ShellElevatedBrush"),
            BorderBrush = ThemeBrush("ShellLineStrongBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)FindResource("RadiusControl"),
            Padding = new Thickness(4, 4, 4, 2),
            Child = list
        };
        _browserHistoryList = list;
        _browserHistoryPopup = new Popup
        {
            PlacementTarget = BrowserAddressBox,
            Placement = PlacementMode.Bottom,
            VerticalOffset = 4,
            AllowsTransparency = true,
            StaysOpen = false,
            Child = border
        };
    }

    private void RecordBrowserHistory(BrowserTabState tab)
    {
        if (tab.IsBlank || tab.Closing)
            return;
        EnsureBrowserHistoryReady();
        _browserHistory?.Record(tab.Url, tab.Title);
    }

    private void UpdateBrowserHistoryTitle(BrowserTabState tab)
    {
        // Title updates are very frequent on chat/web apps. Do not treat each one as a
        // fresh navigation or move the entry to the top of browser history.
        _browserHistory?.UpdateTitle(tab.Url, tab.Title);
    }

    private void SetBrowserAddressText(string value)
    {
        _browserAddressInternalUpdate = true;
        try
        {
            if (!string.Equals(BrowserAddressBox.Text, value, StringComparison.Ordinal))
                BrowserAddressBox.Text = value;
        }
        finally
        {
            _browserAddressInternalUpdate = false;
        }
    }

    private void UpdateBrowserHistorySuggestions()
    {
        if (_browserAddressInternalUpdate || !BrowserAddressBox.IsKeyboardFocusWithin)
        {
            CloseBrowserHistorySuggestions();
            return;
        }

        string query = BrowserAddressBox.Text.Trim();
        if (query.Length == 0)
        {
            CloseBrowserHistorySuggestions();
            return;
        }

        EnsureBrowserHistoryReady();
        IReadOnlyList<BrowserHistoryEntry> matches = _browserHistory?.Search(query, 6)
            ?? Array.Empty<BrowserHistoryEntry>();
        if (matches.Count == 0)
        {
            CloseBrowserHistorySuggestions();
            return;
        }

        _browserHistoryVisibleEntries.Clear();
        _browserHistoryVisibleEntries.AddRange(matches);
        _browserHistorySelection = -1;
        RebuildBrowserHistoryRows();
        if (_browserHistoryPopup is not null)
        {
            // A short address box still gets readable suggestions, kept inside the Web surface.
            double surface = BrowserSurfaceGrid.ActualWidth;
            double width = Math.Clamp(Math.Max(BrowserAddressBox.ActualWidth, Math.Min(surface - 16, 320)), 120, 620);
            double left = BrowserAddressBox.IsVisible ? BrowserAddressBox.TranslatePoint(default, BrowserSurfaceGrid).X : 0;
            _browserHistoryPopup.Width = width;
            _browserHistoryPopup.HorizontalOffset = Math.Min(0, surface - 8 - width - left);
            _browserHistoryPopup.IsOpen = true;
        }
    }

    private void RebuildBrowserHistoryRows()
    {
        if (_browserHistoryList is null)
            return;

        _browserHistoryList.Children.Clear();
        for (int i = 0; i < _browserHistoryVisibleEntries.Count; i++)
        {
            int index = i;
            System.Windows.Controls.Button row = CreateBrowserPageRow(_browserHistoryVisibleEntries[i]);
            // The address box keeps the keyboard; Up and Down move the highlight.
            row.Focusable = false;
            row.Click += (_, _) => _ = NavigateBrowserHistorySelectionAsync(index);
            _browserHistoryList.Children.Add(row);
        }
        PaintBrowserHistorySelection();
    }

    private void PaintBrowserHistorySelection()
    {
        if (_browserHistoryList is null)
            return;
        for (int i = 0; i < _browserHistoryList.Children.Count; i++)
        {
            if (_browserHistoryList.Children[i] is not System.Windows.Controls.Button row)
                continue;
            bool selected = i == _browserHistorySelection;
            if (selected)
                row.Background = ThemeBrush("ShellAccentSoftBrush");
            else
                row.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
            System.Windows.Automation.AutomationProperties.SetItemStatus(row, selected ? "Selected" : string.Empty);
        }
    }

    // One visited page, used by the address suggestions and the new tab.
    private System.Windows.Controls.Button CreateBrowserPageRow(BrowserHistoryEntry entry)
    {
        string name = string.IsNullOrWhiteSpace(entry.Title) ? BrowserTitleFromUrl(entry.Url) : entry.Title;
        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        FrameworkElement icon = SiteTile(entry.Url, BrowserTitleFromUrl(entry.Url), 28);
        icon.Margin = new Thickness(0, 0, 10, 0);
        content.Children.Add(icon);
        var text = new StackPanel { VerticalAlignment = System.Windows.VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = name, Foreground = BrowserTabTitleActiveBrush, FontSize = SettingsSize("TextBodySize"),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        text.Children.Add(new TextBlock
        {
            Text = CompactHistoryAddress(entry.Url), Foreground = BrowserTabTitleInactiveBrush,
            FontSize = SettingsSize("TextCaptionSize"), TextTrimming = TextTrimming.CharacterEllipsis
        });
        Grid.SetColumn(text, 1);
        content.Children.Add(text);
        var row = new System.Windows.Controls.Button
        {
            Content = content, Tag = entry.Url, ToolTip = entry.Url,
            Style = (Style)FindResource("BrowserRecentButtonStyle")
        };
        System.Windows.Automation.AutomationProperties.SetName(row, name);
        return row;
    }

    private bool HandleBrowserHistoryKey(System.Windows.Input.KeyEventArgs e)
    {
        if (_browserHistoryPopup?.IsOpen != true || _browserHistoryVisibleEntries.Count == 0)
            return false;

        if (e.Key == Key.Down)
        {
            _browserHistorySelection = (_browserHistorySelection + 1) % _browserHistoryVisibleEntries.Count;
            PaintBrowserHistorySelection();
            e.Handled = true;
            return true;
        }
        if (e.Key == Key.Up)
        {
            _browserHistorySelection = (_browserHistorySelection - 1 + _browserHistoryVisibleEntries.Count) % _browserHistoryVisibleEntries.Count;
            PaintBrowserHistorySelection();
            e.Handled = true;
            return true;
        }
        if (e.Key == Key.Escape)
        {
            CloseBrowserHistorySuggestions();
            e.Handled = true;
            return true;
        }
        if (e.Key == Key.Enter && _browserHistorySelection >= 0)
        {
            int index = _browserHistorySelection;
            e.Handled = true;
            _ = NavigateBrowserHistorySelectionAsync(index);
            return true;
        }
        return false;
    }

    private async Task NavigateBrowserHistorySelectionAsync(int index)
    {
        if (index < 0 || index >= _browserHistoryVisibleEntries.Count)
            return;
        string url = _browserHistoryVisibleEntries[index].Url;
        CloseBrowserHistorySuggestions();
        await RunBrowserUiActionAsync(() => NavigateActiveBrowserTabAsync(url), "history-suggestion");
    }

    private void CloseBrowserHistorySuggestions()
    {
        if (_browserHistoryPopup is not null)
            _browserHistoryPopup.IsOpen = false;
        _browserHistoryVisibleEntries.Clear();
        _browserHistorySelection = -1;
    }

    // The few latest pages, offered on the new tab. Absent when there is no history.
    private void RefreshBrowserRecentPages()
    {
        EnsureBrowserHistoryReady();
        IReadOnlyList<BrowserHistoryEntry> recent = _browserHistory?.Recent(5)
            ?? Array.Empty<BrowserHistoryEntry>();
        bool hidden = _settings.BrowserRecentHidden;
        BrowserRecentList.Children.Clear();
        foreach (BrowserHistoryEntry entry in hidden ? Array.Empty<BrowserHistoryEntry>() : recent)
        {
            System.Windows.Controls.Button row = CreateBrowserPageRow(entry);
            row.Click += BrowserNewTabQuickLink_Click;
            BrowserRecentList.Children.Add(row);
        }
        BrowserRecentToggleButton.Content = hidden ? "Show" : "Hide";
        System.Windows.Automation.AutomationProperties.SetName(BrowserRecentToggleButton,
            hidden ? "Show recent pages" : "Hide recent pages");
        BrowserRecentPanel.Visibility = recent.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string CompactHistoryAddress(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
            return url;
        string path = uri.PathAndQuery == "/" ? string.Empty : uri.PathAndQuery;
        string value = uri.Host.Replace("www.", string.Empty, StringComparison.OrdinalIgnoreCase) + path;
        return value.Length <= 78 ? value : value[..77] + "…";
    }

    private void DisposeBrowserHistory()
    {
        CloseBrowserHistorySuggestions();
        try { _browserHistory?.Dispose(); } catch { }
        _browserHistory = null;
    }
}
