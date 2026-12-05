using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using WpfButton = System.Windows.Controls.Button;

namespace WorkChatMini;

// Exiting during a download, pausing, the Downloads page, and files that are meant to be looked at.
public partial class MainWindow
{
    private WpfButton[] DownloadPageButtons(string fileName) => _settingsFlyoutRows!.Children.OfType<StackPanel>()
        .Where(panel => panel.Tag is DownloadRecord record && record.FileName.StartsWith(fileName, StringComparison.Ordinal))
        .SelectMany(panel => panel.Children.OfType<WrapPanel>()).SelectMany(actions => actions.Children.OfType<WpfButton>())
        .ToArray();

    private async Task VerifyExitDuringDownloadSelfTest()
    {
        int asked = 0, exits = 0;
        bool answer = false;
        _confirmExit = files =>
        {
            asked++;
            Require(files.Count == 1 && files[0].StartsWith("wcm-exit", StringComparison.Ordinal), "The file is not named.");
            return answer;
        };
        _performExit = () => exits++;

        await RequestExitAsync();
        Require(asked == 0 && exits == 1, "Exit without downloads must not ask.");

        BrowserTabState tab = (await OpenSelfTestTabsAsync(1, load: true))[0];
        (CoreWebView2DownloadOperation operation, _) = await StartHeldDownloadAsync(tab.WebView.CoreWebView2, "exit");
        await RequestExitAsync();
        Require(asked == 1 && exits == 1 && operation.State == CoreWebView2DownloadState.InProgress && AnyActiveDownload,
            "Staying must leave the download running.");

        answer = true;
        await RequestExitAsync();
        Require(asked == 2 && exits == 2 && operation.State == CoreWebView2DownloadState.Interrupted &&
            operation.InterruptReason == CoreWebView2DownloadInterruptReason.UserCanceled,
            $"Confirmed exit did not cancel first: {operation.State}/{operation.InterruptReason}");
        RequireNoDownloads();

        // Closing, Escape and Enter all keep WorkChat running.
        var dialog = new ExitDownloadDialog(this, new[] { "a.zip", "b.zip" });
        Require(dialog.KeepButton.IsDefault && dialog.KeepButton.IsCancel && !dialog.ExitButton.IsDefault &&
            !dialog.ExitButton.IsCancel, "The safe answer is not the default.");
        dialog.Close();
        Require(!dialog.Confirmed, "Closing the dialog counted as consent.");
        var accepted = new ExitDownloadDialog(this, new[] { "a.zip" });
        Click(accepted.ExitButton);
        Require(accepted.Confirmed, "The exit button did not confirm.");
    }

    private async Task VerifyPausedDownloadSelfTest()
    {
        TimeSpan hold = _pausedDownloadHold;
        Action<string> reveal = _revealDownload;
        try
        {
            BrowserTabState[] tabs = await OpenSelfTestTabsAsync(2, load: true);
            await ActivateBrowserTabAsync(tabs[0]);
            CoreWebView2 core = tabs[0].WebView.CoreWebView2;
            (CoreWebView2DownloadOperation operation, string name) = await StartHeldDownloadAsync(core, "pause");
            DownloadEntry entry = _downloads.Single();

            operation.Pause();
            await WaitUntilAsync(() => entry.Paused, "the pause to be noticed");
            Require(HasActiveDownload(core) && tabs[0].ActiveDownloadCount == 1 && GetUpdateBlocker() is not null &&
                DownloadText.Text.StartsWith("Paused ", StringComparison.Ordinal) &&
                Equals(DownloadActionButton.Content, "Resume"), $"A pause was reported as: {DownloadText.Text}");
            await ActivateBrowserTabAsync(tabs[1]);
            await HibernateBrowserTabAsync(tabs[0], "selftest-paused");
            Require(tabs[0].Initialized && !tabs[0].Hibernated, "A paused download lost its view at once.");

            // The page works from any app.
            await SwitchToSiteAsync(MiniSite.Messenger);
            EnsureSettingsFlyout();
            ShowSettingsPage("downloads");
            WpfButton[] buttons = DownloadPageButtons(name);
            Require(buttons.Select(button => (string)button.Content).SequenceEqual(new[] { "Resume", "Cancel" }),
                "A paused download does not offer Resume and Cancel.");
            Click(buttons[0]);
            await WaitUntilAsync(() => !entry.Paused && operation.State == CoreWebView2DownloadState.InProgress,
                "the download to resume");
            Require(DownloadPageButtons(name).Select(button => (string)button.Content).SequenceEqual(new[] { "Cancel" }),
                "The page did not follow the resumed download.");
            await WaitUntilAsync(() => _downloads.Contains(entry), "the resumed download to stay tracked");
            string? revealed = null;
            _revealDownload = path => revealed = path;
            _selfTestServer!.Finish(name);
            await WaitUntilAsync(() => _downloads.Count == 0, "the resumed download to complete");
            string saved = operation.ResultFilePath;
            WpfButton show = DownloadPageButtons(name).Single();
            Click(show);
            Require(revealed == saved && new FileInfo(saved).Length == HeldFileBytes, "The completed row lost the file.");
            File.Delete(saved);
            RequireNoDownloads();

            // The hold is bounded: afterwards the view may be released and nothing stays subscribed.
            // Another tab: a second file from one page would wait for the browser's own permission prompt.
            _pausedDownloadHold = TimeSpan.FromMilliseconds(400);
            await SwitchToSiteAsync(MiniSite.Web);
            await ActivateBrowserTabAsync(tabs[1]);
            core = tabs[1].WebView.CoreWebView2;
            (CoreWebView2DownloadOperation held, string heldName) = await StartHeldDownloadAsync(core, "held");
            DownloadEntry second = _downloads.Single();
            held.Pause();
            await WaitUntilAsync(() => second.Paused, "the second pause");
            await WaitUntilAsync(() => !second.Paused && !second.Active, "the pause limit", 5000);
            Require(tabs[1].ActiveDownloadCount == 0 && GetUpdateBlocker() is null &&
                DownloadText.Text.StartsWith("Download still paused", StringComparison.Ordinal) &&
                Equals(DownloadActionButton.Content, "Resume"), $"After the limit: {DownloadText.Text}");
            await ActivateBrowserTabAsync(tabs[0]);
            await HibernateBrowserTabAsync(tabs[1], "selftest-pause-limit");
            await WaitUntilAsync(() => tabs[1].Hibernated && _downloads.Count == 0, "the held view to be released");
            ShowSettingsPage("downloads");
            Require(DownloadPageButtons(heldName).Length == 0 &&
                _downloadHistory[^1] is { Outcome: DownloadOutcome.Failed, Entry: null },
                $"A released download still offers actions: {_downloadHistory[^1].Outcome}");
            RequireNoDownloads();
        }
        finally
        {
            _pausedDownloadHold = hold;
            _revealDownload = reveal;
            ShowSettingsPage("root");
        }
    }

    // The history is bounded and never written to the settings file.
    private async Task VerifyDownloadHistoryLimitSelfTest()
    {
        for (int i = 0; i < DownloadHistoryLimit + 5; i++)
            AddDownloadRecord($"file{i}.bin", "Discord", string.Empty).Outcome = DownloadOutcome.Completed;
        Require(_downloadHistory.Count == DownloadHistoryLimit && _downloadHistory[0].FileName == "file5.bin",
            "The download list grows without limit.");
        Require(!System.Text.Json.JsonSerializer.Serialize(_settings).Contains("file24.bin", StringComparison.Ordinal),
            "A downloaded file name reached the settings.");
        EnsureSettingsFlyout();
        ShowSettingsPage("downloads");
        Require(_settingsFlyoutRows!.Children.OfType<StackPanel>().Count(panel => panel.Tag is DownloadRecord) ==
            DownloadHistoryLimit && DownloadPageButtons("file24").Single().Content is "Show in folder",
            "The Downloads page does not list the history.");
        ShowSettingsPage("root");

        // The Web tools menu leads to the same page.
        BrowserDownloadsMenuItem_Click(this, new RoutedEventArgs());
        await WaitUntilAsync(() => _settingsPage == "downloads" && _settingsFlyout!.IsOpen, "the Downloads page", 3000);
        _settingsFlyout!.IsOpen = false;
    }
}
