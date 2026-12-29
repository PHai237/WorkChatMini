using System.Windows;
using System.Windows.Automation;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace WorkChatMini;

// Add or change one new tab shortcut or bookmark.
internal sealed class BrowserShortcutDialog : ThemedDialog
{
    private readonly System.Windows.Controls.TextBlock _problem;
    private readonly int _nameLimit;

    internal WpfTextBox NameBox { get; }
    internal WpfTextBox AddressBox { get; }
    internal BrowserShortcutEntry? Result { get; private set; }

    internal BrowserShortcutDialog(Window owner, BrowserShortcutEntry? existing, string kind = "shortcut",
        int nameLimit = BrowserShortcuts.MaxNameLength)
        : base(owner, existing is null ? $"Add {kind}" : $"Edit {kind}", 380)
    {
        NameBox = AddField("Name", existing?.Name ?? string.Empty, nameLimit);
        _nameLimit = nameLimit;
        AddressBox = AddField("Address", existing?.Url ?? string.Empty, 2048);
        _problem = AddText(string.Empty, "ShellWarningBrush", 0);
        _problem.Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(_problem, AutomationLiveSetting.Polite);

        var cancel = AddAction("Cancel");
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close();
        var save = AddAction("Save", "ShellAccentBrush");
        save.IsDefault = true;
        save.Click += (_, _) =>
        {
            if (TrySubmit())
                DialogResult = true;
        };
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    // Fills Result from the two fields, or says what is wrong with them. A missing name becomes the host.
    internal bool TrySubmit()
    {
        Result = null;
        bool valid = BrowserShortcuts.TryAddress(AddressBox.Text, out string url);
        _problem.Text = valid ? string.Empty : "Enter a web address, for example https://example.com";
        _problem.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
        if (!valid)
            return false;
        if (!BrowserShortcuts.TryName(NameBox.Text, out string name, _nameLimit))
            BrowserShortcuts.TryName(new Uri(url).Host.Replace("www.", string.Empty, StringComparison.OrdinalIgnoreCase), out name);
        Result = new BrowserShortcutEntry { Name = name, Url = url };
        return true;
    }

    private WpfTextBox AddField(string label, string value, int maxLength)
    {
        AddText(label, "ShellMutedBrush", 4).FontSize = Number("TextCaptionSize");
        var box = new WpfTextBox
        {
            Text = value, MaxLength = maxLength, Margin = new Thickness(0, 0, 0, 12),
            Style = (Style)System.Windows.Application.Current.FindResource("ModernDialogTextBox")
        };
        AutomationProperties.SetName(box, label);
        Body.Children.Add(box);
        return box;
    }
}
