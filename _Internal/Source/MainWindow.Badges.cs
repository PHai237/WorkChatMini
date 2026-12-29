using System.Windows.Automation;

namespace WorkChatMini;

// Counts on the Messenger, Discord and Zalo icons: what arrived since the app was last looked at,
// not the page's whole unread backlog. Messenger and Discord put a count in their title; Zalo does
// not, so its own notifications are counted. Nothing about a message is kept.
public partial class MainWindow
{
    private int _zaloNewCount;

    private int NewMessageCount(MiniSite site, DateTimeOffset now) => !ChatAlertsKeepAlive(site) ? 0
        : _restNew.GetValueOrDefault(site) + (_chatChecking == site ? 0
            : site == MiniSite.Zalo ? _zaloNewCount
            : _unreadTitles.TryGetValue(site, out UnreadTitleTracker? tracker) ? tracker.NewCount(now) : 0);

    private void RefreshRailBadges()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        foreach (MiniSite site in AlertSites)
        {
            if (IsBeingRead(site))
            {
                _restNew.Remove(site);
                if (IsSiteInitialized(site))
                    EndChatRest(site);
                if (_unreadTitles.TryGetValue(site, out UnreadTitleTracker? tracker))
                    tracker.MarkSeen();
                else
                    _zaloNewCount = 0;
            }
            int count = NewMessageCount(site, now);
            string text = count <= 0 ? string.Empty : count > 99 ? "99+" : count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            System.Windows.Controls.Button button = GetSiteButton(site);
            if (RailBadge.GetText(button) == text)
                continue;
            bool arrived = text.Length > 0;
            RailBadge.SetText(button, text);
            if (arrived)
                PlaySeasonScene(site);
            AutomationProperties.SetHelpText(button, count <= 0 ? string.Empty : $"{text} new");
        }
    }
}
