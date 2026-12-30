using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace WorkChatMini;

// Downloads of every view: app views, Web tabs and companion windows. WebView2 keeps its own
// download UI and save behaviour. Tapple watches each operation, so that the view running it is
// neither suspended nor released, and shows one status line that also covers hidden views.
public partial class MainWindow
{
    private sealed class DownloadEntry
    {
        public required CoreWebView2 Core { get; init; }
        public required CoreWebView2DownloadOperation Operation { get; init; }
        public required string FileName { get; init; }
        public required string Source { get; init; }
        public bool Active { get; set; } = true;
        public Action Detach { get; set; } = () => { };
        public Action<bool>? ActiveChanged { get; init; }
        public required DownloadRecord Record { get; init; }
        // Paused by the user: still protects the view, until the hold timer ends.
        public bool Paused { get; set; }
        public DispatcherTimer? Hold { get; set; }
    }

    private static readonly TimeSpan DownloadResultDuration = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan DownloadProblemDuration = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan DownloadReleaseLimit = TimeSpan.FromHours(2);

    // Entries stay only while Tapple still listens to the operation.
    private readonly List<DownloadEntry> _downloads = new();
    private DispatcherTimer? _downloadResultTimer;
    private long _lastDownloadProgressPaint;
    private bool _downloadBarDismissed;
    private DownloadEntry? _downloadBarEntry;
    // Replaced by the self-test, which must not start Explorer.
    private Action<string> _revealDownload = RevealInExplorer;

    private bool AnyActiveDownload => _downloads.Any(entry => entry.Active);

    private bool HasActiveDownload(CoreWebView2? core) =>
        core is not null && _downloads.Any(entry => entry.Active && ReferenceEquals(entry.Core, core));

    private bool HasActiveDownload(MiniSite site) =>
        site is not (MiniSite.Web or MiniSite.Story) && IsSiteInitialized(site) &&
        HasActiveDownload(GetWebView(site).CoreWebView2);

    private void TrackDownload(CoreWebView2 core, CoreWebView2DownloadStartingEventArgs e, string source,
        Action<bool>? activeChanged = null)
    {
        CoreWebView2DownloadOperation operation = e.DownloadOperation;
        // The native download UI keeps its prompts, its choice of folder and its own controls.
        e.Handled = false;
        // When the browser retries a broken transfer by itself, it announces a new operation and
        // never ends the old one. The new one takes the old one's place.
        DownloadEntry? retried = _downloads.FirstOrDefault(item => ReferenceEquals(item.Core, core) &&
            !item.Paused && item.Operation.InterruptReason != CoreWebView2DownloadInterruptReason.None &&
            string.Equals(item.Operation.ResultFilePath, e.ResultFilePath, StringComparison.OrdinalIgnoreCase));
        string fileName = SafeDownloadFileName(e.ResultFilePath);
        var entry = new DownloadEntry
        {
            Core = core,
            Operation = operation,
            FileName = fileName,
            Source = retried?.Source ?? source,
            ActiveChanged = retried?.ActiveChanged ?? activeChanged,
            Record = retried?.Record ?? AddDownloadRecord(fileName, source, e.ResultFilePath)
        };

        void OnState(object? _, object __) => DownloadStateChanged(entry);
        void OnProgress(object? _, object __) => DownloadProgressed(entry);
        operation.StateChanged += OnState;
        operation.BytesReceivedChanged += OnProgress;
        entry.Detach = () =>
        {
            try
            {
                operation.StateChanged -= OnState;
                operation.BytesReceivedChanged -= OnProgress;
            }
            catch
            {
                // The operation goes away together with its view.
            }
        };

        _downloads.Add(entry);
        entry.ActiveChanged?.Invoke(true);
        if (retried is not null)
        {
            if (retried.Active)
            {
                retried.Active = false;
                retried.ActiveChanged?.Invoke(false);
            }
            RemoveDownload(retried);
        }
        else
        {
            _downloadBarDismissed = false;
        }
        AppLogger.Info("DOWNLOAD",
            $"{(retried is null ? "Started" : "Retried by the browser")} | source={entry.Source} | file={LogFile(entry)} | host={(entry.Source == PrivateDownloadSource ? "private" : SafeHost(operation.Uri))} | active={_downloads.Count(item => item.Active)}");
        RecordPerformanceEvent("DOWNLOAD", $"start source={entry.Source}; file={LogFile(entry)}");
        // A suspended or low-memory target must not apply to a view that is now transferring.
        ApplyLiveMemoryTargets();
        UpdateDownloadRecord(entry, DownloadOutcome.Running);
        ShowDownloadProgress(entry);
    }

    private void DownloadStateChanged(DownloadEntry entry)
    {
        if (!_downloads.Contains(entry))
            return;

        CoreWebView2DownloadState state = entry.Operation.State;
        if (state == CoreWebView2DownloadState.InProgress)
        {
            // Resumed, here or from the native download UI.
            bool resumed = entry.Paused || !entry.Active;
            StopPausedHold(entry);
            if (!entry.Active)
            {
                entry.Active = true;
                entry.ActiveChanged?.Invoke(true);
            }
            if (resumed)
            {
                UpdateDownloadRecord(entry, DownloadOutcome.Running);
                ShowDownloadProgress(entry);
            }
            return;
        }

        bool completed = state == CoreWebView2DownloadState.Completed;
        CoreWebView2DownloadInterruptReason reason = entry.Operation.InterruptReason;
        bool canceled = !completed && reason == CoreWebView2DownloadInterruptReason.UserCanceled;
        bool resumable = !completed && !canceled && entry.Operation.CanResume;
        if (resumable && reason == CoreWebView2DownloadInterruptReason.UserPaused)
        {
            PauseDownload(entry);
            return;
        }
        StopPausedHold(entry);
        bool wasActive = entry.Active;
        entry.Active = false;
        if (wasActive)
            entry.ActiveChanged?.Invoke(false);
        if (!resumable)
            RemoveDownload(entry);

        string outcome = completed ? "Completed" : canceled ? "Canceled" : "Interrupted";
        string message = $"{outcome} | source={entry.Source} | file={LogFile(entry)} | bytes={entry.Operation.BytesReceived}" +
            (completed ? string.Empty : $" | reason={reason} | resumable={resumable}");
        if (completed || canceled)
            AppLogger.Info("DOWNLOAD", message);
        else
            AppLogger.Warn("DOWNLOAD", message);
        RecordPerformanceEvent("DOWNLOAD", $"{outcome.ToLowerInvariant()} source={entry.Source}");
        if (completed)
            entry.Record.FilePath = entry.Operation.ResultFilePath;
        UpdateDownloadRecord(entry, completed ? DownloadOutcome.Completed : canceled ? DownloadOutcome.Canceled
            : resumable ? DownloadOutcome.Interrupted : DownloadOutcome.Failed, reason.ToString());

        if (wasActive)
            ShowDownloadResult(entry, completed, canceled);
    }

    private void RemoveDownload(DownloadEntry entry)
    {
        StopPausedHold(entry);
        entry.Detach();
        _downloads.Remove(entry);
    }

    // Called when a view is released: nothing about its downloads may keep it alive afterwards.
    private void ForgetDownloads(CoreWebView2? core)
    {
        if (core is null)
            return;
        foreach (DownloadEntry entry in _downloads.Where(item => ReferenceEquals(item.Core, core)).ToArray())
        {
            bool wasActive = entry.Active;
            if (wasActive)
            {
                entry.Active = false;
                entry.ActiveChanged?.Invoke(false);
                AppLogger.Warn("DOWNLOAD", $"View released during a download | source={entry.Source} | file={LogFile(entry)}");
            }
            RemoveDownload(entry);
            if (entry.Record.Entry == entry)
                UpdateDownloadRecord(entry, wasActive ? DownloadOutcome.Stopped : DownloadOutcome.Failed, entry.Record.Detail);
            if (_downloadBarEntry != entry)
                continue;
            if (wasActive)
            {
                HideDownloadBar();
            }
            else
            {
                // A reported failure stays readable; only the offer to resume goes with the view.
                _downloadBarEntry = null;
                DownloadActionButton.Visibility = Visibility.Collapsed;
            }
        }
    }

    // Waits, with an upper limit, until a view that is about to be released has finished.
    private async Task WaitForDownloadsBeforeReleaseAsync(CoreWebView2? core, string source)
    {
        if (!HasActiveDownload(core))
            return;

        AppLogger.Info("DOWNLOAD", $"View release delayed for active download | source={source}");
        DateTimeOffset deadline = DateTimeOffset.UtcNow.Add(DownloadReleaseLimit);
        while (!_isExiting && HasActiveDownload(core) && DateTimeOffset.UtcNow < deadline)
            await Task.Delay(250);

        if (HasActiveDownload(core))
            AppLogger.Warn("DOWNLOAD", $"View release limit reached | source={source}");
    }

    // ------------------------------------------------------------------ pages left in place

    // The document each app view and Web tab is showing, as reported when it started loading.
    private readonly Dictionary<CoreWebView2, (ulong Navigation, bool ErrorPage)> _shownPages = new();

    // A navigation that fails without ever replacing the document, such as one that turns into a
    // download or is superseded, left the page working: reloading it would only lose state.
    private bool LeftPageUnchanged(CoreWebView2? core, CoreWebView2NavigationCompletedEventArgs e) =>
        !e.IsSuccess && core is not null &&
        _shownPages.TryGetValue(core, out (ulong Navigation, bool ErrorPage) shown) &&
        !shown.ErrorPage && shown.Navigation != e.NavigationId;

    // ------------------------------------------------------------------ status line

    private void DownloadProgressed(DownloadEntry entry)
    {
        if (!entry.Active || entry.Paused)
            return;
        PaintDownloadRecord(entry);
        if (_downloadBarEntry != entry || Stopwatch.GetElapsedTime(_lastDownloadProgressPaint).TotalMilliseconds < 250)
            return;
        PaintDownloadProgress(entry);
    }

    private void ShowDownloadProgress(DownloadEntry entry)
    {
        _downloadResultTimer?.Stop();
        _downloadBarEntry = entry;
        DownloadActionButton.Content = entry.Paused ? "Resume" : "Cancel";
        DownloadActionButton.Visibility = Visibility.Visible;
        DownloadProgress.Visibility = Visibility.Visible;
        DownloadBar.Visibility = _downloadBarDismissed || _isExiting ? Visibility.Collapsed : Visibility.Visible;
        PaintDownloadProgress(entry);
    }

    private void PaintDownloadProgress(DownloadEntry entry)
    {
        _lastDownloadProgressPaint = Stopwatch.GetTimestamp();
        double received = entry.Operation.BytesReceived;
        double total = Convert.ToDouble(entry.Operation.TotalBytesToReceive);
        bool known = total > 0 && received <= total;
        int others = _downloads.Count(item => item.Active) - 1;
        DownloadText.Text = $"{(entry.Paused ? "Paused" : "Downloading")} {entry.FileName} · {DownloadAmount(entry.Operation)}" +
            (others > 0 ? $" (+{others} more)" : string.Empty);
        DownloadProgress.IsIndeterminate = false;
        DownloadProgress.Value = known ? received / total * 100 : 0;
        DownloadProgress.Visibility = known ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowDownloadResult(DownloadEntry entry, bool completed, bool canceled)
    {
        // A problem is always reported; while others still run, success just moves on to them.
        DownloadEntry? next = _downloads.LastOrDefault(item => item.Active && !item.Paused);
        if (next is not null && (completed || canceled))
        {
            ShowDownloadProgress(next);
            return;
        }

        _downloadBarEntry = entry;
        CoreWebView2DownloadInterruptReason reason = entry.Operation.InterruptReason;
        bool resumable = !completed && !canceled && CanResumeDownload(entry);
        DownloadText.Text = completed ? $"Downloaded {entry.FileName}"
            : canceled ? $"Download canceled: {entry.FileName}"
            : reason == CoreWebView2DownloadInterruptReason.UserPaused ? $"Download still paused: {entry.FileName}"
            : $"Download failed: {entry.FileName} ({reason})";
        DownloadProgress.Visibility = Visibility.Collapsed;
        DownloadActionButton.Content = resumable ? "Resume" : "Show in folder";
        DownloadActionButton.Visibility = completed || resumable ? Visibility.Visible : Visibility.Collapsed;
        DownloadBar.Visibility = _isExiting ? Visibility.Collapsed : Visibility.Visible;
        AnnounceLiveRegion(DownloadText);

        if (_downloadResultTimer is null)
        {
            _downloadResultTimer = new DispatcherTimer(DispatcherPriority.Background);
            _downloadResultTimer.Tick += (_, _) =>
            {
                _downloadResultTimer.Stop();
                if (_downloads.LastOrDefault(item => item.Active) is { } running)
                    ShowDownloadProgress(running);
                else
                    HideDownloadBar();
            };
        }
        _downloadResultTimer.Stop();
        _downloadResultTimer.Interval = completed ? DownloadResultDuration : DownloadProblemDuration;
        _downloadResultTimer.Start();
    }

    private static void AnnounceLiveRegion(UIElement element) =>
        System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(element)?
            .RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);

    private void HideDownloadBar()
    {
        _downloadResultTimer?.Stop();
        _downloadBarEntry = null;
        DownloadText.Text = string.Empty;
        DownloadBar.Visibility = Visibility.Collapsed;
    }

    private void DownloadActionButton_Click(object sender, RoutedEventArgs e)
    {
        DownloadEntry? entry = _downloadBarEntry;
        if (entry is null)
            return;
        if (entry.Paused || CanResumeDownload(entry))
            ResumeDownload(entry);
        else if (entry.Active)
            CancelDownload(entry);
        else
            ActOnDownload(entry, "Show in folder", operation =>
            {
                if (operation.State == CoreWebView2DownloadState.Completed)
                    _revealDownload(operation.ResultFilePath);
            });
    }

    private void DownloadCloseButton_Click(object sender, RoutedEventArgs e)
    {
        // Hides the line only; a running download continues and its result is still reported.
        _downloadBarDismissed = AnyActiveDownload;
        _downloadResultTimer?.Stop();
        DownloadBar.Visibility = Visibility.Collapsed;
    }

    // Selects the file in its folder. It is never opened or run from here.
    private static void RevealInExplorer(string path)
    {
        if (!File.Exists(path) || path.Contains('"'))
            return;
        string shell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        using Process? explorer = Process.Start(new ProcessStartInfo(shell, $"/select,\"{path}\"")
        {
            UseShellExecute = false
        });
    }
}
