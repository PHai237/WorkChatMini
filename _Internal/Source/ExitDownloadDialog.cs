using System.Windows;
using WpfButton = System.Windows.Controls.Button;

namespace WorkChatMini;

// Asked before exiting during a download. Enter, Escape and closing all keep WorkChat running.
internal sealed class ExitDownloadDialog : ThemedDialog
{
    private const int ListedFiles = 4;

    internal ExitDownloadDialog(Window owner, IReadOnlyList<string> files)
        : base(owner, files.Count == 1 ? "A download is still running" : "Downloads are still running", 420)
    {
        AddText(files.Count == 1 ? "Exiting now cancels this download:" : $"Exiting now cancels these {files.Count} downloads:",
            "ShellTextBrush", 6);
        foreach (string file in files.Take(ListedFiles))
        {
            var line = AddText(file, "ShellTextBrush", 2);
            line.TextWrapping = TextWrapping.NoWrap;
            line.TextTrimming = TextTrimming.CharacterEllipsis;
            line.ToolTip = file;
        }
        if (files.Count > ListedFiles)
            AddText($"and {files.Count - ListedFiles} more", bottom: 2);
        AddText("To let it finish, keep WorkChat running. Closing the window only hides it.", bottom: 4).Margin =
            new Thickness(0, 10, 0, 4);

        KeepButton = AddAction("Keep WorkChat open");
        KeepButton.IsCancel = true;
        KeepButton.IsDefault = true;
        KeepButton.Click += (_, _) => Close();
        ExitButton = AddAction(files.Count == 1 ? "Cancel download and exit" : "Cancel downloads and exit",
            "ShellDangerBrush");
        ExitButton.Click += (_, _) =>
        {
            Confirmed = true;
            Close();
        };
        Loaded += (_, _) =>
        {
            Activate();
            KeepButton.Focus();
        };
    }

    internal WpfButton KeepButton { get; }

    internal WpfButton ExitButton { get; }

    internal bool Confirmed { get; private set; }
}
