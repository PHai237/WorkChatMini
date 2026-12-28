using System.Windows;
using Microsoft.Web.WebView2.Core;
using Forms = System.Windows.Forms;

namespace WorkChatMini;

// Alerts WorkChat shows itself. Messenger and Discord do not always create a web notification in
// WebView2, so a rising unread count in their title is announced from the tray icon instead.
public partial class MainWindow
{
    private static readonly TimeSpan PageAlertGrace = TimeSpan.FromMilliseconds(2500);
    private static readonly TimeSpan PageAlertCovers = TimeSpan.FromSeconds(8);

    private readonly Dictionary<MiniSite, UnreadTitleTracker> _unreadTitles = new()
    {
        [MiniSite.Messenger] = new UnreadTitleTracker("Messenger", "Facebook"),
        [MiniSite.Discord] = new UnreadTitleTracker("Discord")
    };
    private readonly Dictionary<MiniSite, DateTimeOffset> _pageAlertAt = new();
    private MiniSite? _trayMessageSite;
    // Replaced by the self-test, which has no tray icon.
    private Action<string, string>? _showTrayMessage;

    private bool IsBeingRead(MiniSite site) => IsForegroundSite(site) && (IsActive || HasActiveCompanion);

    private void UnreadCore_DocumentTitleChanged(object? sender, object e)
    {
        if (sender is CoreWebView2 core && TryGetConfiguredSite(sender, out MiniSite site))
            ObserveUnreadTitle(site, core.DocumentTitle, DateTimeOffset.UtcNow);
    }

    private void ObserveUnreadTitle(MiniSite site, string? title, DateTimeOffset now)
    {
        if (!_unreadTitles.TryGetValue(site, out UnreadTitleTracker? tracker))
            return;
        int count = tracker.Observe(title, now);
        if (IsBeingRead(site))
        {
            tracker.MarkSeen();
            return;
        }
        if (count == 0 || !ChatAlertsKeepAlive(site))
            return;
        tracker.MarkAlerted();
        _ = ShowUnreadAlertAsync(site, count);
    }

    // The page gets a moment to show its own notification, which has the sender and the text.
    private async Task ShowUnreadAlertAsync(MiniSite site, int count)
    {
        await Task.Delay(PageAlertGrace);
        if (_isExiting || !ChatAlertsKeepAlive(site) || IsBeingRead(site))
            return;
        bool covered = _pageAlertAt.TryGetValue(site, out DateTimeOffset shown) && DateTimeOffset.UtcNow - shown < PageAlertCovers;
        AppLogger.Info("NOTIFY", $"Unread count rose | site={site} | unread={count} | shownByPage={covered}");
        if (!covered)
            ShowTrayMessage(site.ToString(), count == 1 ? "New message" : $"New message ({count} unread)", site);
    }

    private void ShowTrayMessage(string title, string text, MiniSite? site)
    {
        _trayMessageSite = site;
        if (_showTrayMessage is not null)
            _showTrayMessage(title, text);
        else
            _trayIcon?.ShowBalloonTip(6000, title, text, Forms.ToolTipIcon.None);
    }

    private void OpenTrayMessageTarget()
    {
        if (_isExiting)
            return;
        BringShellForward();
        if (_trayMessageSite is { } site)
            _ = SwitchToSiteSafeAsync(site);
    }

    // One line per page load, so the log shows why a page stays silent.
    private async Task LogPageAlertStateAsync(MiniSite site)
    {
        if (AppRuntime.IsSelfTest || !AlertSites.Contains(site))
            return;
        try
        {
            if (GetWebView(site).CoreWebView2 is not { } core)
                return;
            string state = await core.ExecuteScriptAsync(
                "(()=>[typeof Notification==='undefined'?'missing':Notification.permission," +
                "navigator.serviceWorker&&navigator.serviceWorker.controller?'worker':'no-worker'].join('/'))()");
            AppLogger.Info("NOTIFY", $"Page alert state | site={site} | enabled={ChatAlertsKeepAlive(site)} | permission={state.Trim('"')}");
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException)
        {
            AppLogger.Warn("NOTIFY", $"Page alert state unavailable | site={site} | {ex.Message}");
        }
    }
}
