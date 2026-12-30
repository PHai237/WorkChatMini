using Microsoft.Web.WebView2.Core;
using System.Windows;

namespace WorkChatMini;

public partial class MainWindow
{
    private static readonly MiniSite[] AlertSites =
        { MiniSite.Messenger, MiniSite.Discord, MiniSite.Zalo };

    private static bool ChatAlertOriginMatches(MiniSite site, string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.Port != 443 ||
            !string.IsNullOrEmpty(uri.UserInfo))
            return false;
        return site switch
        {
            MiniSite.Messenger => uri.Host.Equals("www.messenger.com", StringComparison.OrdinalIgnoreCase) ||
                                  uri.Host.Equals("messenger.com", StringComparison.OrdinalIgnoreCase),
            MiniSite.Discord => uri.Host.Equals("discord.com", StringComparison.OrdinalIgnoreCase),
            MiniSite.Zalo => uri.Host.Equals("chat.zalo.me", StringComparison.OrdinalIgnoreCase) ||
                             uri.Host.Equals("zalo.me", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    private static string[] ChatAlertOrigins(MiniSite site) => site switch
    {
        MiniSite.Messenger => new[] { "https://www.messenger.com", "https://messenger.com" },
        MiniSite.Discord => new[] { "https://discord.com" },
        MiniSite.Zalo => new[] { "https://chat.zalo.me", "https://zalo.me" },
        _ => Array.Empty<string>()
    };

    private bool ChatAlertsKeepAlive(MiniSite site) => !IsLocked(site) && ChatAlertPreference(site);

    private bool ChatAlertPreference(MiniSite site) => site switch
    {
        MiniSite.Messenger => _settings.MessengerNotificationsEnabled,
        MiniSite.Discord => _settings.DiscordNotificationsEnabled,
        MiniSite.Zalo => _settings.ZaloNotificationsEnabled,
        _ => false
    };

    private bool AnyChatAlertsEnabled() => AlertSites.Any(ChatAlertsKeepAlive);

    private void SetChatAlertPreference(MiniSite site, bool enabled)
    {
        switch (site)
        {
            case MiniSite.Messenger: _settings.MessengerNotificationsEnabled = enabled; break;
            case MiniSite.Discord: _settings.DiscordNotificationsEnabled = enabled; break;
            case MiniSite.Zalo: _settings.ZaloNotificationsEnabled = enabled; break;
        }
        // Keep older versions from mistaking individual preferences for an opt-out.
        _settings.ChatNotificationsEnabled = AlertSites.Any(ChatAlertPreference);
    }

    private static bool IsNotificationPermissionBlocked(CoreWebView2PermissionKind kind) =>
        kind == CoreWebView2PermissionKind.Notifications;

    private void Core_PermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        if (!IsNotificationPermissionBlocked(e.PermissionKind))
            return;
        MiniSite site = TryGetConfiguredSite(sender, out MiniSite mapped) ? mapped : MiniSite.Web;
        bool allow = ChatAlertsKeepAlive(site) && ChatAlertOriginMatches(site, e.Uri);
        e.State = allow ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
        AppLogger.Info("NOTIFY", $"Notification permission | site={site} | enabled={allow} | host={SafeHost(e.Uri)}");
    }

    private void Core_NotificationReceived(MiniSite site, CoreWebView2NotificationReceivedEventArgs e)
    {
        try
        {
            bool allow = ChatAlertsKeepAlive(site) && ChatAlertOriginMatches(site, e.SenderOrigin);
            // Every app is announced the same way, from the tray icon, so the page's own notification
            // is never shown by WebView2. The page is still told what happened to it.
            e.Handled = true;
            if (allow)
            {
                ShowPageAlert(site, e.Notification);
                _pageAlertAt[site] = DateTimeOffset.UtcNow;
                if (site == MiniSite.Zalo && !IsBeingRead(site))
                {
                    _zaloNewCount++;
                    _ = ProveZaloCountAsync();
                }
                RefreshRailBadges();
            }
            AppLogger.Info("NOTIFY", $"Notification | site={site} | allowed={allow}");
        }
        catch (Exception ex)
        {
            AppLogger.Warn("NOTIFY", $"Notification handler | site={site} | {ex.Message}");
        }
    }

    private async Task ApplyChatAlertPermissionsAsync(CoreWebView2 core, MiniSite site)
    {
        if (site is not (MiniSite.Messenger or MiniSite.Discord or MiniSite.Zalo))
            return;

        foreach (string origin in ChatAlertOrigins(site))
        {
            try
            {
                await core.Profile.SetPermissionStateAsync(
                    CoreWebView2PermissionKind.Notifications, origin,
                    ChatAlertsKeepAlive(site) ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny);
            }
            catch (Exception ex)
            {
                AppLogger.Warn("NOTIFY", $"Could not update {site} permission | host={SafeHost(origin)} | {ex.Message}");
            }
        }
    }

    private void ChatNotificationsMenuItem_Click(object sender, RoutedEventArgs e)
    {
        // Legacy native menu and the gear button both use the same Settings page.
        _ = Dispatcher.BeginInvoke(new Action(OpenChatAlertSettings),
            System.Windows.Threading.DispatcherPriority.Background);
    }

    private async Task ApplyChatAlertChoiceAsync(MiniSite site, bool enabled)
    {
        if (site is not (MiniSite.Messenger or MiniSite.Discord or MiniSite.Zalo))
            return;
        SetChatAlertPreference(site, enabled);
        _settings.Save();
        AppLogger.Info("NOTIFY", $"Chat alert | site={site} | enabled={enabled}");
        try
        {
            if (IsSiteInitialized(site))
            {
                CoreWebView2? core = GetWebView(site).CoreWebView2;
                if (core is not null)
                    await ApplyChatAlertPermissionsAsync(core, site);
            }
            if (enabled && !_isExiting && !AppRuntime.IsSelfTest && !IsLocked(site))
            {
                await EnsureSiteInitializedAsync(site);
                WakeSiteIfNeeded(site, markUsed: false);
                if (!IsForegroundSite(site))
                    GetWebView(site).Visibility = Visibility.Collapsed;
            }
            ApplyKeepAliveMemoryTargets();
        }
        catch (Exception ex)
        {
            AppLogger.Warn("NOTIFY", $"Chat alert preference | site={site} | {ex.Message}");
        }
    }

    // Initialize each chat lazily AFTER the first app becomes usable.
    // WebView2 page notifications cannot arrive for a tab that was never created.
    private async Task EnsureChatAlertSitesReadyAsync()
    {
        if (!AnyChatAlertsEnabled() || _isExiting || AppRuntime.IsSelfTest)
            return;
        foreach (MiniSite site in AlertSites)
        {
            if (_isExiting)
                break;
            if (!ChatAlertsKeepAlive(site) || StartResting(site, DateTimeOffset.UtcNow))
                continue;
            try
            {
                await EnsureSiteInitializedAsync(site);
                // A user may enable alerts after this renderer was previously suspended.
                // Simply finding an initialized WebView is not enough to receive messages.
                WakeSiteIfNeeded(site, markUsed: false);
                if (!IsForegroundSite(site))
                    GetWebView(site).Visibility = Visibility.Collapsed;
                ApplyKeepAliveMemoryTargets();
            }
            catch (Exception ex)
            {
                AppLogger.Warn("NOTIFY", $"Background chat initialization failed | site={site} | {ex.Message}");
            }
            await Task.Delay(TimeSpan.FromMilliseconds(450));
        }
    }
}
