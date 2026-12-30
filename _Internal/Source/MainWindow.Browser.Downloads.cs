using Microsoft.Web.WebView2.Core;

namespace WorkChatMini;

public partial class MainWindow
{
    private void ConfigureBrowserDownloadExperience(CoreWebView2 core)
    {
        try
        {
            core.DefaultDownloadDialogCornerAlignment = CoreWebView2DefaultDownloadDialogCornerAlignment.TopRight;
            core.DefaultDownloadDialogMargin = new System.Drawing.Point(8, 8);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("BROWSER", $"Download UI configuration failed | {ex.Message}");
        }
    }

    private void BrowserCore_DownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        if (sender is not CoreWebView2 core)
            return;
        BrowserTabState? tab = FindBrowserTabForCore(sender);
        if (tab is null)
        {
            // A closed or replaced tab whose view is kept only for a transfer the browser retries.
            if (HasActiveDownload(core))
                TrackDownload(core, e, "closed-tab");
            return;
        }

        TrackDownload(core, e, tab.Private ? PrivateDownloadSource : $"tab-{tab.Id}", active =>
        {
            tab.ActiveDownloadCount = Math.Max(0, tab.ActiveDownloadCount + (active ? 1 : -1));
            tab.LastUsedAt = DateTimeOffset.UtcNow;
        });

        // The tab was opened for this file and never showed a page: leave the user where they were.
        if (tab is { OpenedForLink: true, HasShownPage: false })
        {
            tab.RevealWhenShown = false;
            // The browser process can crash when a view closes under its own download list, which nobody sees here:
            // 13 of 45 test rounds failed with the list, 0 of 40 without it. Tapple's own list still has the file.
            e.Handled = true;
            DispatchLink(() => RetireLinkTabAsync(tab, returnToSource: true));
        }
    }

    private async Task WaitForBrowserDownloadsBeforeDisposeAsync(BrowserTabState tab)
    {
        if (tab.ActiveDownloadCount <= 0)
            return;

        AppLogger.Info("DOWNLOAD", $"Tab disposal delayed for active download | tab={tab.Id} | active={tab.ActiveDownloadCount}");
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddHours(2);
        while (!_isExiting && tab.ActiveDownloadCount > 0 && DateTimeOffset.UtcNow < deadline)
            await Task.Delay(500);

        if (tab.ActiveDownloadCount > 0)
            AppLogger.Warn("DOWNLOAD", $"Tab disposal timeout | tab={tab.Id} | active={tab.ActiveDownloadCount}");
    }

    private static string SafeDownloadFileName(string? path)
    {
        try
        {
            string? name = System.IO.Path.GetFileName(path);
            return string.IsNullOrWhiteSpace(name) ? "download" : name;
        }
        catch
        {
            return "download";
        }
    }
}
