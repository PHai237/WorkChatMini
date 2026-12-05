using Microsoft.Web.WebView2.Core;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using WpfButton = System.Windows.Controls.Button;

namespace WorkChatMini;

// The Downloads page of Settings, reachable from every app, and pausing. The list lasts as long as
// WorkChat runs: file names are never written to the settings file.
public partial class MainWindow
{
    private enum DownloadOutcome { Running, Paused, Interrupted, Completed, Canceled, Failed, Stopped }

    private sealed class DownloadRecord
    {
        public required string FileName { get; init; }
        public required string Source { get; init; }
        public string FilePath { get; set; } = string.Empty;
        public DownloadOutcome Outcome { get; set; }
        public string Detail { get; set; } = string.Empty;
        // Set while the browser can still act on the transfer.
        public DownloadEntry? Entry { get; set; }
        public TextBlock? Status { get; set; }
        public long PaintedAt { get; set; }
    }

    private const int DownloadHistoryLimit = 20;
    private readonly List<DownloadRecord> _downloadHistory = new();
    // How long a paused download keeps its view loaded. Shortened by the self-test.
    private TimeSpan _pausedDownloadHold = TimeSpan.FromMinutes(10);

    private DownloadRecord AddDownloadRecord(string fileName, string source, string path)
    {
        var record = new DownloadRecord { FileName = fileName, Source = source, FilePath = path };
        _downloadHistory.Add(record);
        while (_downloadHistory.Count > DownloadHistoryLimit &&
            _downloadHistory.FirstOrDefault(item => item.Entry is null) is { } oldest && oldest != record)
            _downloadHistory.Remove(oldest);
        return record;
    }

    private void UpdateDownloadRecord(DownloadEntry entry, DownloadOutcome outcome, string detail = "")
    {
        DownloadRecord record = entry.Record;
        record.Outcome = outcome;
        record.Detail = detail;
        record.Entry = outcome is DownloadOutcome.Running or DownloadOutcome.Paused or DownloadOutcome.Interrupted
            ? entry : null;
        RefreshDownloadsPage();
    }

    private void RefreshDownloadsPage()
    {
        if (_settingsPage == "downloads" && !_isExiting)
            ShowSettingsPage("downloads");
    }

    // ------------------------------------------------------------------ pausing

    // A pause is the user's intent to continue, so the view stays loaded, but not for ever.
    private void PauseDownload(DownloadEntry entry)
    {
        if (entry.Paused)
            return;
        entry.Paused = true;
        if (!entry.Active)
        {
            entry.Active = true;
            entry.ActiveChanged?.Invoke(true);
        }
        var hold = new DispatcherTimer(DispatcherPriority.Background) { Interval = _pausedDownloadHold };
        hold.Tick += (_, _) => EndPausedHold(entry);
        entry.Hold = hold;
        hold.Start();
        AppLogger.Info("DOWNLOAD", $"Paused | source={entry.Source} | file={entry.FileName}");
        UpdateDownloadRecord(entry, DownloadOutcome.Paused);
        if (_downloadBarEntry is null || _downloadBarEntry == entry)
            ShowDownloadProgress(entry);
    }

    private static void StopPausedHold(DownloadEntry entry)
    {
        entry.Hold?.Stop();
        entry.Hold = null;
        entry.Paused = false;
    }

    private void EndPausedHold(DownloadEntry entry)
    {
        if (!entry.Paused || !_downloads.Contains(entry))
            return;
        StopPausedHold(entry);
        entry.Active = false;
        entry.ActiveChanged?.Invoke(false);
        AppLogger.Info("DOWNLOAD", $"Pause limit reached, view no longer held | source={entry.Source} | file={entry.FileName}");
        UpdateDownloadRecord(entry, DownloadOutcome.Interrupted, "paused too long");
        if (_downloadBarEntry == entry)
            ShowDownloadResult(entry, completed: false, canceled: false);
        ApplyLiveMemoryTargets();
    }

    private static bool CanResumeDownload(DownloadEntry entry)
    {
        try
        {
            return entry.Operation.State == CoreWebView2DownloadState.Interrupted && entry.Operation.CanResume;
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException
            or System.Runtime.InteropServices.COMException)
        {
            return false;
        }
    }

    private void ActOnDownload(DownloadEntry entry, string what, Action<CoreWebView2DownloadOperation> action)
    {
        try
        {
            action(entry.Operation);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("DOWNLOAD", $"{what} failed | file={entry.FileName} | {ex.Message}");
        }
    }

    private void ResumeDownload(DownloadEntry entry) => ActOnDownload(entry, "Resume", operation => operation.Resume());

    private void CancelDownload(DownloadEntry entry) => ActOnDownload(entry, "Cancel", operation => operation.Cancel());

    // ------------------------------------------------------------------ Settings page

    private static string DescribeDownloadSource(string source) =>
        source.StartsWith("tab-", StringComparison.Ordinal) || source == "closed-tab" ? "Web"
        : source.StartsWith("companion-", StringComparison.Ordinal) ? source["companion-".Length..] + " window"
        : source;

    private static string DownloadAmount(CoreWebView2DownloadOperation operation)
    {
        try
        {
            double received = operation.BytesReceived;
            double total = Convert.ToDouble(operation.TotalBytesToReceive);
            return total > 0 && received <= total ? $"{received / total:P0}" : $"{received / (1024 * 1024):0.0} MB";
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException
            or System.Runtime.InteropServices.COMException)
        {
            return string.Empty;
        }
    }

    private static string DownloadStatusText(DownloadRecord record)
    {
        string state = record.Outcome switch
        {
            DownloadOutcome.Running => "Downloading " + (record.Entry is { } live ? DownloadAmount(live.Operation) : string.Empty),
            DownloadOutcome.Paused => "Paused " + (record.Entry is { } held ? DownloadAmount(held.Operation) : string.Empty),
            DownloadOutcome.Interrupted => $"Interrupted ({record.Detail})",
            DownloadOutcome.Completed => "Completed",
            DownloadOutcome.Canceled => "Canceled",
            DownloadOutcome.Failed => $"Failed ({record.Detail})",
            _ => "Stopped because its page was closed"
        };
        return $"{state.TrimEnd()} · {DescribeDownloadSource(record.Source)}";
    }

    private void AddDownloadSettingsRows()
    {
        if (_settingsFlyoutRows is null)
            return;
        if (_downloadHistory.Count == 0)
            SettingsHint("Nothing has been downloaded since WorkChat started.");
        for (int i = _downloadHistory.Count - 1; i >= 0; i--)
            _settingsFlyoutRows.Children.Add(CreateDownloadRow(_downloadHistory[i]));
        SettingsRule();
        bool listAvailable = DownloadListCore() is not null;
        SettingsAction("Browser download list", OpenBrowserDownloadList, enabled: listAvailable,
            subtitle: listAvailable ? "WebView2's own list, with earlier files" : "Open a page first to use it");
    }

    private StackPanel CreateDownloadRow(DownloadRecord record)
    {
        var panel = new StackPanel { Margin = new Thickness(9, 6, 9, 6), Tag = record };
        TextBlock name = SettingsText(record.FileName, SettingsSize("TextBodySize"), FontWeights.Normal,
            SettingsBrush("ShellTextBrush"));
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.ToolTip = record.FileName;
        TextBlock status = SettingsText(DownloadStatusText(record), SettingsSize("TextCaptionSize"), FontWeights.Normal,
            SettingsBrush(record.Outcome == DownloadOutcome.Failed ? "ShellDangerBrush" : "ShellMutedBrush"));
        record.Status = status;
        panel.Children.Add(name);
        panel.Children.Add(status);

        var actions = new WrapPanel();
        void Add(string label, Action action)
        {
            var button = new WpfButton
            {
                Content = label, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 6, 6, 0),
                Style = (Style)FindResource("PanelActionButtonStyle")
            };
            AutomationProperties.SetName(button, $"{label}: {record.FileName}");
            button.Click += (_, _) => action();
            actions.Children.Add(button);
        }
        if (record.Entry is { } entry)
        {
            if (record.Outcome == DownloadOutcome.Paused || record.Outcome == DownloadOutcome.Interrupted && CanResumeDownload(entry))
                Add("Resume", () => ResumeDownload(entry));
            Add("Cancel", () => CancelDownload(entry));
        }
        else if (record.Outcome == DownloadOutcome.Completed)
        {
            Add("Show in folder", () => _revealDownload(record.FilePath));
        }
        if (actions.Children.Count > 0)
            panel.Children.Add(actions);
        return panel;
    }

    // Progress changes one line of text; the page is rebuilt only when a download changes state.
    private void PaintDownloadRecord(DownloadEntry entry)
    {
        DownloadRecord record = entry.Record;
        if (_settingsPage != "downloads" || record.Status is not { } status ||
            System.Diagnostics.Stopwatch.GetElapsedTime(record.PaintedAt).TotalMilliseconds < 250)
            return;
        record.PaintedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        status.Text = DownloadStatusText(record);
    }

    private string DownloadsSummary()
    {
        int running = _downloads.Count(item => item.Active);
        return running > 0 ? $"{running} active" : string.Empty;
    }

    private CoreWebView2? DownloadListCore()
    {
        if (_activeSite == MiniSite.Web)
            return _activeBrowserTab is { Initialized: true } tab ? tab.WebView.CoreWebView2 : null;
        return _activeSite != MiniSite.Story && IsSiteInitialized(_activeSite) ? GetWebView(_activeSite).CoreWebView2 : null;
    }

    private void OpenBrowserDownloadList()
    {
        try
        {
            DownloadListCore()?.OpenDefaultDownloadDialog();
        }
        catch (Exception ex)
        {
            AppLogger.Warn("DOWNLOAD", $"Browser download list failed | {ex.Message}");
        }
    }

    private void ShowDownloadsPage()
    {
        EnsureSettingsFlyout();
        if (_settingsFlyout is null)
            return;
        UpdateSettingsFlyoutSize();
        ShowSettingsPage("downloads");
        _settingsFlyout.IsOpen = true;
    }
}
