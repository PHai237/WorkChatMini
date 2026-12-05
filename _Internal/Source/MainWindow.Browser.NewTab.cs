using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WpfButton = System.Windows.Controls.Button;
using WpfContextMenu = System.Windows.Controls.ContextMenu;
using WpfImage = System.Windows.Controls.Image;
using WpfMenuItem = System.Windows.Controls.MenuItem;

namespace WorkChatMini;

// The new tab page: the user's shortcuts and, unless hidden, the latest pages from history. It is
// plain WPF: no view is created for it and nothing is fetched, so site icons are drawn locally.
public partial class MainWindow
{
    private bool _editingShortcuts;
    private readonly List<WpfMenuItem> _shortcutMenuItems = new();
    // Replaced by the self-test, which cannot answer a modal dialog.
    private Func<BrowserShortcutEntry?, BrowserShortcutEntry?>? _shortcutPrompt;

    private IReadOnlyList<BrowserShortcutEntry> CurrentShortcuts() =>
        _settings.BrowserShortcuts ?? BrowserShortcuts.CreateDefaults();

    private void RefreshBrowserShortcuts()
    {
        IReadOnlyList<BrowserShortcutEntry> shortcuts = CurrentShortcuts();
        if (shortcuts.Count == 0)
            _editingShortcuts = false;
        BrowserShortcutPanel.Children.Clear();
        for (int i = 0; i < shortcuts.Count; i++)
            BrowserShortcutPanel.Children.Add(CreateShortcutTile(i, shortcuts[i], shortcuts.Count));
        if (shortcuts.Count < BrowserShortcuts.MaxCount)
        {
            WpfButton add = CreateTile(SymbolTile(""), "Add", "Add shortcut");
            add.Click += (_, _) => PromptForShortcut(null);
            BrowserShortcutPanel.Children.Add(add);
        }
        if (shortcuts.Count == 0)
        {
            WpfButton restore = CreateTile(SymbolTile(""), "Defaults", "Restore default shortcuts");
            restore.Click += (_, _) => RestoreDefaultShortcuts();
            BrowserShortcutPanel.Children.Add(restore);
        }
        BrowserShortcutsEditButton.Content = _editingShortcuts ? "Done" : "Edit";
        BrowserShortcutsEditButton.Visibility = shortcuts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        BrowserShortcutsEditButton.ToolTip = _editingShortcuts ? "Finish editing shortcuts" : "Change, reorder or remove shortcuts";
        AutomationProperties.SetName(BrowserShortcutsEditButton, _editingShortcuts ? "Finish editing shortcuts" : "Edit shortcuts");
        ArrangeNewTabPage();
    }

    private WpfButton CreateShortcutTile(int index, BrowserShortcutEntry shortcut, int count)
    {
        FrameworkElement icon = SiteTile(shortcut.Url, shortcut.Name, 36);
        if (_editingShortcuts)
        {
            var marked = new Grid { Width = 36, Height = 36 };
            marked.Children.Add(icon);
            marked.Children.Add(new Border
            {
                Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = ThemeBrush("ShellAccentBrush"),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment = System.Windows.VerticalAlignment.Top, Margin = new Thickness(0, -4, -6, 0),
                Child = SymbolText("", 9, "ShellOnAccentBrush")
            });
            icon = marked;
        }
        WpfButton tile = CreateTile(icon, shortcut.Name, _editingShortcuts ? $"Edit {shortcut.Name}" : shortcut.Name);
        tile.Tag = shortcut.Url;
        tile.ToolTip = _editingShortcuts ? $"Options for {shortcut.Name}" : $"{shortcut.Url}\nRight-click to edit";
        WpfContextMenu menu = BuildShortcutMenu(index, shortcut, count);
        tile.ContextMenu = menu;
        if (_editingShortcuts)
        {
            tile.BorderBrush = ThemeBrush("ShellLineStrongBrush");
            tile.Click += (_, _) => OpenContextMenuFrom(tile, menu);
        }
        else
        {
            tile.Click += BrowserNewTabQuickLink_Click;
        }
        tile.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Delete) return;
            e.Handled = true;
            RemoveShortcut(index);
        };
        return tile;
    }

    private WpfContextMenu BuildShortcutMenu(int index, BrowserShortcutEntry shortcut, int count)
    {
        var menu = new WpfContextMenu { Style = (Style)FindResource("DarkContextMenuStyle") };
        menu.Items.Add(BrowserMenuItem("Open", () => _ = RunBrowserUiActionAsync(
            () => NavigateActiveBrowserTabAsync(shortcut.Url), "shortcut-open")));
        menu.Items.Add(BrowserMenuItem("Edit…", () => PromptForShortcut(index)));
        WpfMenuItem earlier = BrowserMenuItem("Move earlier", () => MoveShortcut(index, -1));
        earlier.IsEnabled = index > 0;
        menu.Items.Add(earlier);
        WpfMenuItem later = BrowserMenuItem("Move later", () => MoveShortcut(index, 1));
        later.IsEnabled = index < count - 1;
        menu.Items.Add(later);
        menu.Items.Add(BrowserMenuItem("Remove", () => RemoveShortcut(index)));
        menu.Items.Add(new Separator());
        WpfMenuItem restore = BrowserMenuItem("Restore default shortcuts", RestoreDefaultShortcuts);
        restore.IsEnabled = _settings.BrowserShortcuts is not null;
        menu.Items.Add(restore);
        return menu;
    }

    private void PromptForShortcut(int? index)
    {
        BrowserShortcutEntry? existing = index is { } at && at < CurrentShortcuts().Count ? CurrentShortcuts()[at] : null;
        BrowserShortcutEntry? result;
        if (_shortcutPrompt is not null)
        {
            result = _shortcutPrompt(existing);
        }
        else
        {
            var dialog = new BrowserShortcutDialog(this, existing);
            result = dialog.ShowDialog() == true ? dialog.Result : null;
        }
        if (result is null)
            return;
        List<BrowserShortcutEntry> shortcuts = EditableShortcuts();
        int target;
        if (index is { } position && position < shortcuts.Count)
            shortcuts[target = position] = result;
        else if (shortcuts.Count < BrowserShortcuts.MaxCount)
        {
            shortcuts.Add(result);
            target = shortcuts.Count - 1;
        }
        else
            return;
        SaveShortcuts(target);
    }

    private void MoveShortcut(int index, int delta)
    {
        List<BrowserShortcutEntry> shortcuts = EditableShortcuts();
        int target = index + delta;
        if (index < 0 || index >= shortcuts.Count || target < 0 || target >= shortcuts.Count)
            return;
        (shortcuts[index], shortcuts[target]) = (shortcuts[target], shortcuts[index]);
        SaveShortcuts(target);
    }

    // No question first, but the removal can be taken back.
    private void RemoveShortcut(int index)
    {
        List<BrowserShortcutEntry> shortcuts = EditableShortcuts();
        if (index < 0 || index >= shortcuts.Count)
            return;
        BrowserShortcutEntry removed = shortcuts[index];
        shortcuts.RemoveAt(index);
        SaveShortcuts(Math.Min(index, shortcuts.Count - 1));
        ShowNotice($"Removed the shortcut \"{removed.Name}\".", "Undo", () =>
        {
            List<BrowserShortcutEntry> current = EditableShortcuts();
            if (current.Count < BrowserShortcuts.MaxCount)
            {
                current.Insert(Math.Min(index, current.Count), removed);
                SaveShortcuts(index);
            }
            return Task.CompletedTask;
        });
    }

    private void RestoreDefaultShortcuts()
    {
        List<BrowserShortcutEntry>? previous = _settings.BrowserShortcuts;
        _settings.BrowserShortcuts = null;
        _editingShortcuts = false;
        SaveShortcuts(0);
        if (previous is { Count: > 0 })
        {
            ShowNotice("Default shortcuts restored.", "Undo", () =>
            {
                _settings.BrowserShortcuts = previous;
                SaveShortcuts(0);
                return Task.CompletedTask;
            });
        }
    }

    private List<BrowserShortcutEntry> EditableShortcuts() =>
        _settings.BrowserShortcuts ??= BrowserShortcuts.CreateDefaults();

    private void SaveShortcuts(int focusIndex)
    {
        _settings.Save();
        RefreshBrowserShortcuts();
        RefreshShortcutMenu();
        // The tiles were rebuilt; keyboard users stay where they were.
        if (LastInputWasKeyboard && focusIndex >= 0 && focusIndex < BrowserShortcutPanel.Children.Count)
            (BrowserShortcutPanel.Children[focusIndex] as WpfButton)?.Focus();
    }

    private void BrowserShortcutsEditButton_Click(object sender, RoutedEventArgs e)
    {
        _editingShortcuts = !_editingShortcuts;
        RefreshBrowserShortcuts();
    }

    private void BrowserRecentToggleButton_Click(object sender, RoutedEventArgs e)
    {
        _settings.BrowserRecentHidden = !_settings.BrowserRecentHidden;
        _settings.Save();
        RefreshBrowserRecentPages();
    }

    // The tools menu lists the same shortcuts, for use while a page is open.
    private void RefreshShortcutMenu()
    {
        if (BrowserQuickButton.ContextMenu is not { } menu)
            return;
        foreach (WpfMenuItem item in _shortcutMenuItems)
            menu.Items.Remove(item);
        _shortcutMenuItems.Clear();
        int position = menu.Items.IndexOf(BrowserShortcutSeparator);
        foreach (BrowserShortcutEntry shortcut in CurrentShortcuts())
        {
            string url = shortcut.Url;
            WpfMenuItem item = BrowserMenuItem(shortcut.Name,
                () => _ = RunBrowserUiActionAsync(() => NavigateActiveBrowserTabAsync(url), "quick-link"));
            item.Tag = url;
            menu.Items.Insert(position++, item);
            _shortcutMenuItems.Add(item);
        }
        BrowserShortcutSeparator.Visibility = _shortcutMenuItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BrowserNewTabScroller_SizeChanged(object sender, SizeChangedEventArgs e) => ArrangeNewTabPage();

    private void ArrangeNewTabPage()
    {
        double width = BrowserNewTabScroller.ActualWidth;
        double height = BrowserNewTabScroller.ActualHeight;
        if (width <= 0)
            return;
        bool narrow = WorkChatResponsiveLayout.UseCompactBrowserBar(width);
        bool low = height < 300;
        BrowserNewTabContent.Margin = new Thickness(narrow ? 8 : 20, low ? 8 : 24, narrow ? 8 : 20, low ? 8 : 24);
        foreach (WpfButton tile in BrowserShortcutPanel.Children.OfType<WpfButton>())
            tile.Width = narrow ? 80 : 88;
    }

    private WpfButton CreateTile(FrameworkElement icon, string label, string name)
    {
        icon.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
        var content = new StackPanel();
        content.Children.Add(icon);
        content.Children.Add(new TextBlock
        {
            Text = label, FontSize = SettingsSize("TextCaptionSize"), Foreground = ThemeBrush("ShellTextBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0)
        });
        var tile = new WpfButton { Content = content, Style = (Style)FindResource("BrowserShortcutTileStyle") };
        AutomationProperties.SetName(tile, name);
        return tile;
    }

    // The app's own pixel icon for its sites; otherwise the first letter of the name.
    private FrameworkElement SiteTile(string url, string name, double side)
    {
        FrameworkElement inner;
        if (PixelIconKeyFor(url) is { } key)
        {
            var image = new WpfImage { Source = (ImageSource)FindResource(key), Width = side * 0.66, Height = side * 0.66 };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
            inner = image;
        }
        else
        {
            inner = new TextBlock
            {
                Text = Monogram(name),
                FontSize = side * 0.38, FontWeight = FontWeights.SemiBold, Foreground = ThemeBrush("ShellAccentBrush"),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            };
        }
        return TileSurface(inner, side, "ShellElevatedBrush");
    }

    // Two letters, so that neighbours such as Gmail and GitHub stay apart without fetching icons.
    private static string Monogram(string name)
    {
        System.Text.Rune[] letters = name.EnumerateRunes().Where(System.Text.Rune.IsLetterOrDigit).ToArray();
        if (letters.Length == 0)
            return "#";
        System.Text.Rune[] capitals = letters.Where(System.Text.Rune.IsUpper).Take(2).ToArray();
        if (capitals.Length == 2)
            return $"{capitals[0]}{capitals[1]}";
        return System.Text.Rune.ToUpperInvariant(letters[0]) +
            (letters.Length > 1 ? System.Text.Rune.ToLowerInvariant(letters[1]).ToString() : string.Empty);
    }

    private FrameworkElement SymbolTile(string glyph) => TileSurface(SymbolText(glyph, 14, "ShellMutedBrush"), 36, "ShellSurfaceBrush");

    private Border TileSurface(FrameworkElement inner, double side, string brush) => new()
    {
        Width = side, Height = side, Child = inner, Background = ThemeBrush(brush),
        BorderBrush = ThemeBrush("ShellLineBrush"), BorderThickness = new Thickness(1),
        CornerRadius = (CornerRadius)FindResource("RadiusControl")
    };

    private TextBlock SymbolText(string glyph, double size, string brush) => new()
    {
        Text = glyph, FontFamily = SymbolFont, FontSize = size, Foreground = ThemeBrush(brush),
        HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
        VerticalAlignment = System.Windows.VerticalAlignment.Center
    };

    // Compared label by label, so a look-alike host never borrows an app's icon.
    private static string? PixelIconKeyFor(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
            return null;
        string host = uri.IdnHost.ToLowerInvariant();
        bool On(string domain) => host == domain || host.EndsWith("." + domain, StringComparison.Ordinal);
        return On("messenger.com") ? "MessengerPixelIcon"
            : On("facebook.com") ? "FacebookPixelIcon"
            : On("youtube.com") ? "YouTubePixelIcon"
            : On("discord.com") ? "DiscordPixelIcon"
            : On("zalo.me") ? "ZaloPixelIcon"
            : null;
    }
}
