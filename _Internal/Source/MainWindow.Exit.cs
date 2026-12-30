namespace WorkChatMini;

// Leaving on request. Restarting after a browser crash and installing an update still call
// ExitApplication: the first has already lost its views, the second refuses to start during a download.
public partial class MainWindow
{
    private static readonly TimeSpan ExitCancelLimit = TimeSpan.FromSeconds(2);

    private bool _exitRequested;
    private ExitDownloadDialog? _exitDialog;
    // Replaced by the self-test, which must neither wait on a dialog nor end the process.
    private Func<IReadOnlyList<string>, bool>? _confirmExit;
    private Action? _performExit;

    private void RequestExit() => _ = RequestExitAsync();

    private async Task RequestExitAsync()
    {
        if (_isExiting)
            return;
        if (_exitRequested)
        {
            _exitDialog?.Activate();
            return;
        }

        _exitRequested = true;
        try
        {
            string[] running = _downloads.Where(entry => entry.Active).Select(entry => entry.FileName).ToArray();
            if (running.Length > 0)
            {
                if (!(_confirmExit ?? AskToCancelDownloads)(running))
                {
                    AppLogger.Info("APP", $"Exit dropped, downloads continue | active={running.Length}");
                    return;
                }
                await CancelDownloadsForExitAsync();
            }
            InstallPreparedOnExit();
            (_performExit ?? ExitApplication)();
        }
        catch (Exception ex)
        {
            AppLogger.Error("APP", "Exit request failed", ex);
        }
        finally
        {
            _exitRequested = false;
        }
    }

    private bool AskToCancelDownloads(IReadOnlyList<string> files)
    {
        var dialog = new ExitDownloadDialog(this, files);
        _exitDialog = dialog;
        try
        {
            dialog.ShowDialog();
            return dialog.Confirmed;
        }
        finally
        {
            _exitDialog = null;
        }
    }

    // Canceled properly, the browser removes the partial files. The wait is bounded: exit must happen.
    private async Task CancelDownloadsForExitAsync()
    {
        foreach (DownloadEntry entry in _downloads.Where(item => item.Active).ToArray())
            CancelDownload(entry);
        DateTimeOffset deadline = DateTimeOffset.UtcNow.Add(ExitCancelLimit);
        while (AnyActiveDownload && DateTimeOffset.UtcNow < deadline)
            await Task.Delay(50);
    }
}
