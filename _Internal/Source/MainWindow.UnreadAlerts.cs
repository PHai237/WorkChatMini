using System.Windows;
using Microsoft.Web.WebView2.Core;
using Forms = System.Windows.Forms;

namespace WorkChatMini;

// All chat alerts come from the tray icon and look alike. A page's own notification has the sender and
// the text; Messenger and Discord do not always create one in WebView2, so a rising unread count in
// their title is announced instead. Message text is only handed to Windows, never logged or stored.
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
    // The page notification behind the tray message on screen, so a click can open that conversation.
    private CoreWebView2Notification? _trayPageAlert;
    private DateTimeOffset _trayMessageAt;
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
        RefreshRailBadges();
        if (IsBeingRead(site))
            return;
        // A look at a closed app compares and announces by itself.
        if (count == 0 || _chatChecking == site || !ChatAlertsKeepAlive(site))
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

    private void ShowPageAlert(MiniSite site, CoreWebView2Notification notification)
    {
        ShowTrayMessage(site.ToString(), PageAlertText(site.ToString(), notification.Title, notification.Body), site);
        _trayPageAlert = notification;
        ReportPageAlert(notification, shown => shown.ReportShown());
    }

    // "Anna: See you at 8". The title is left out when it only repeats the app's name.
    internal static string PageAlertText(string app, string? title, string? body)
    {
        static string Clean(string? text) => string.Join(' ', (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        string from = Clean(title), message = Clean(body);
        if (from.Equals(app, StringComparison.OrdinalIgnoreCase))
            from = string.Empty;
        string text = from.Length == 0 ? message : message.Length == 0 ? from : $"{from}: {message}";
        // Windows shows at most 255 characters and refuses an empty text.
        return text.Length == 0 ? "New message" : text.Length > 240 ? text[..239] + "…" : text;
    }

    private static void ReportPageAlert(CoreWebView2Notification notification, Action<CoreWebView2Notification> report)
    {
        try { report(notification); }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException or ArgumentException)
        {
            // The page may have closed since; the message itself was shown.
            AppLogger.Warn("NOTIFY", $"Page alert state not reported | {ex.GetType().Name}");
        }
    }

    // Windows reports the message that was just replaced as closed after the new one is up, so a
    // report right after showing belongs to the old one.
    private void TrayMessageClosed()
    {
        if (DateTimeOffset.UtcNow - _trayMessageAt > TimeSpan.FromSeconds(1.5))
            ForgetPageAlert();
    }

    // The message left the screen, or another one takes its place.
    private void ForgetPageAlert()
    {
        if (_trayPageAlert is not { } notification)
            return;
        _trayPageAlert = null;
        ReportPageAlert(notification, closed => closed.ReportClosed());
    }

    private void ShowTrayMessage(string title, string text, MiniSite? site)
    {
        ForgetPageAlert();
        _trayMessageAt = DateTimeOffset.UtcNow;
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
            _ = OpenAlertedAppAsync(site, _trayPageAlert);
        _trayPageAlert = null;
    }

    // Clicked is reported after the app is on screen; the page then opens the conversation itself.
    private async Task OpenAlertedAppAsync(MiniSite site, CoreWebView2Notification? notification)
    {
        await SwitchToSiteSafeAsync(site);
        if (notification is not null && !_isExiting)
            ReportPageAlert(notification, clicked => clicked.ReportClicked());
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
