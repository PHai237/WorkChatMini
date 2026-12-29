using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace WorkChatMini;

// Chat apps that nobody uses are closed to free their memory and opened again every ten minutes, one
// after the other, only to see whether the unread count rose. The price is that a message is announced
// up to ten minutes late and that a call to a closed app does not ring; Settings can switch it off.
public partial class MainWindow
{
    private readonly Dictionary<MiniSite, ChatRest> _restingChats = new();
    // New messages found while an app was closed, until the app is looked at.
    private readonly Dictionary<MiniSite, int> _restNew = new();
    private readonly Dictionary<MiniSite, DateTimeOffset> _chatPageAt = new();
    private MiniSite? _chatChecking;
    private bool _chatResting;
    private static readonly TimeSpan ChatCheckStep = TimeSpan.FromSeconds(1);

    // Zalo keeps no count in its title. Its unread marks are small numbers on red; both the total and
    // each conversation carry one, so the sum says whether something arrived, not how many.
    private const string ZaloUnreadScript =
        "(()=>{let sum=0;for(const e of document.querySelectorAll('span,div,i,em,b,p')){if(e.childElementCount)continue;" +
        "const m=/^(\\d{1,3})\\+?$/.exec((e.textContent||'').trim());if(!m)continue;let n=e;for(let k=0;n&&k<3;k++,n=n.parentElement){" +
        "const c=/rgba?\\((\\d+), (\\d+), (\\d+)(?:, ([\\d.]+))?\\)/.exec(getComputedStyle(n).backgroundColor);" +
        "if(c&&+c[1]>180&&+c[2]<110&&+c[3]<110&&(c[4]===undefined||+c[4]>.5)){sum+=+m[1];break}}}return sum})()";

    // Text that was typed and not sent would be lost with the page.
    private const string DraftScript =
        "(()=>[...document.querySelectorAll('[contenteditable=\"true\"],textarea')].some(e=>" +
        "(e.value||e.textContent||'').replace(/[\\s\\uFEFF\\u200B]/g,'').length>0))()";

    // The conversation list, so that a look never opens a conversation.
    private static string ChatCheckUrl(MiniSite site) =>
        site == MiniSite.Discord ? "https://discord.com/channels/@me" : GetSiteHomeUrl(site);

    private bool HasOtherLiveView(MiniSite site) =>
        StatusSites.Any(other => other != site && other != MiniSite.Web && IsSiteInitialized(other)) ||
        _browserTabs.Any(tab => tab.Initialized);

    private bool MayRestChat(MiniSite site, DateTimeOffset now) =>
        _settings.ChatRestEnabled && !_isExiting && AlertSites.Contains(site) && IsSiteInitialized(site) &&
        !_hibernatedSites.Contains(site) && !_siteInitializationTasks.ContainsKey(site) && _chatChecking != site &&
        !IsForegroundSite(site) && now - _lastSiteUsedAt[site] >= ChatRest.CloseAfter &&
        _chatPageAt.TryGetValue(site, out DateTimeOffset loaded) && now - loaded >= ChatRest.CloseAfter &&
        (ChatAlertsKeepAlive(site) ? site != MiniSite.Zalo || _settings.ZaloUnreadReadable
            : GetResourcePolicy(site) != ResourcePolicy.KeepAlive) &&
        IsSafeToClose(site);

    private bool IsSafeToClose(MiniSite site) =>
        !HasActiveDownload(site) && !IsSitePlayingAudio(site) && _companions.Count == 0 && HasOtherLiveView(site) &&
        !(site == MiniSite.Discord && IsDiscordCallProtectionActive());

    // From the resource sweep: closes what is idle, then starts at most one look.
    private async Task RestIdleChatsAsync(DateTimeOffset now)
    {
        if (_chatResting)
            return;
        _chatResting = true;
        try
        {
            foreach (MiniSite site in AlertSites)
                if (MayRestChat(site, now))
                    await RestChatAsync(site, now);
        }
        finally { _chatResting = false; }

        if (_chatChecking is not null || _isExiting)
            return;
        foreach ((MiniSite site, ChatRest rest) in _restingChats.OrderBy(item => item.Value.CheckedAt).ToArray())
            if (ChatAlertsKeepAlive(site) && _hibernatedSites.Contains(site) && rest.IsDue(now))
            {
                _ = CheckRestingChatAsync(site, rest);
                return;
            }
    }

    private async Task RestChatAsync(MiniSite site, DateTimeOffset now)
    {
        if (GetWebView(site).CoreWebView2 is not { } core)
            return;
        if (core.IsSuspended)
            core.Resume();
        if (await AskPageAsync(core, DraftScript) == "true")
            return;
        int unread = await ReadUnreadAsync(site, core);
        if (_unreadTitles.TryGetValue(site, out UnreadTitleTracker? tracker))
            unread = Math.Max(unread, tracker.Count(now));
        // The page may have been opened while it was answering.
        if (!MayRestChat(site, now) || !ReferenceEquals(core, GetWebView(site).CoreWebView2))
            return;
        _restNew[site] = NewMessageCount(site, now);
        ForgetLiveCount(site, now);
        _restingChats[site] = new ChatRest(unread, now);
        CloseChat(site, core.Source);
        RefreshRailBadges();
    }

    private void CloseChat(MiniSite site, string url)
    {
        HibernatePinnedSite(site, ChatAlertOriginMatches(site, url) ? url : GetSiteHomeUrl(site), "chat-rest");
        if (!_hibernatedSites.Contains(site))
            _restingChats.Remove(site);
    }

    private void ForgetLiveCount(MiniSite site, DateTimeOffset now)
    {
        if (_unreadTitles.TryGetValue(site, out UnreadTitleTracker? tracker))
            tracker.PageLoaded(now);
        else
            _zaloNewCount = 0;
    }

    // Opened by the user, or kept open: the live page counts again from here.
    private void EndChatRest(MiniSite site) => _restingChats.Remove(site);

    private async Task CheckRestingChatAsync(MiniSite site, ChatRest rest)
    {
        _chatChecking = site;
        DateTimeOffset start = DateTimeOffset.UtcNow;
        rest.CheckedAt = start;
        string returnTo = _hibernateRestoreUrl.TryGetValue(site, out string? saved) ? saved : GetSiteHomeUrl(site);
        int? count = null;
        try
        {
            // The browser may still be closing with the last view.
            if (!HasOtherLiveView(site))
                await Task.Delay(TimeSpan.FromSeconds(3));
            if (_isExiting || !_hibernatedSites.Contains(site) || IsForegroundSite(site))
                return;
            _hibernateRestoreUrl[site] = ChatCheckUrl(site);
            await EnsureSiteInitializedAsync(site);
            ChatRest.Reading? reading = null;
            while (count is null && DateTimeOffset.UtcNow - start < ChatRest.GiveUp)
            {
                await Task.Delay(ChatCheckStep);
                if (_isExiting || !_restingChats.ContainsKey(site) || !IsSiteInitialized(site))
                    return;
                if (IsForegroundSite(site))
                {
                    EndChatRest(site);
                    return;
                }
                if (_siteHealth[site].State != "Ready" || GetWebView(site).CoreWebView2 is not { } core)
                    continue;
                DateTimeOffset now = DateTimeOffset.UtcNow;
                reading ??= new ChatRest.Reading(now);
                count = reading.Take(await ReadUnreadAsync(site, core), now);
            }
            FinishChatCheck(site, rest, count, start);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("NOTIFY", $"Chat check failed | site={site} | {ex.Message}");
        }
        finally
        {
            _chatChecking = null;
            if (_restingChats.ContainsKey(site) && !_isExiting && IsSiteInitialized(site))
            {
                ForgetLiveCount(site, DateTimeOffset.UtcNow);
                if (!IsForegroundSite(site) && IsSafeToClose(site))
                    CloseChat(site, returnTo);
                else
                    EndChatRest(site);
            }
            RefreshRailBadges();
        }
    }

    private void FinishChatCheck(MiniSite site, ChatRest rest, int? count, DateTimeOffset start)
    {
        if (count is not { } unread)
        {
            AppLogger.Warn("NOTIFY", $"Chat check got no answer | site={site} | state={_siteHealth[site].State}");
            return;
        }
        int arrived = rest.Arrived(unread);
        bool byPage = _pageAlertAt.TryGetValue(site, out DateTimeOffset shown) && shown >= start;
        // Zalo's sum has every message twice: once in the total and once at its conversation.
        int added = site == MiniSite.Zalo && arrived > 0 ? Math.Max(1, arrived / 2) : arrived;
        if (byPage)
            added = Math.Max(1, added);
        _restNew[site] = Math.Min(_restNew.GetValueOrDefault(site) + added, Math.Max(unread, added));
        AppLogger.Info("NOTIFY", $"Chat check | site={site} | arrived={added} | shownByPage={byPage} | seconds={(DateTimeOffset.UtcNow - start).TotalSeconds:0}");
        if (added > 0 && !byPage)
            ShowTrayMessage(site.ToString(), added == 1 ? "New message" : $"{added} new messages", site);
    }

    private async Task<int> ReadUnreadAsync(MiniSite site, CoreWebView2 core)
    {
        if (site != MiniSite.Zalo)
            return UnreadTitleTracker.TryReadCount(core.DocumentTitle, out int count) ? count : 0;
        return int.TryParse(await AskPageAsync(core, ZaloUnreadScript), out int sum) ? sum : 0;
    }

    private static async Task<string> AskPageAsync(CoreWebView2 core, string script)
    {
        try { return await core.ExecuteScriptAsync(script).WaitAsync(TimeSpan.FromSeconds(3)); }
        catch (Exception ex) when (ex is TimeoutException or InvalidOperationException or ObjectDisposedException or System.Runtime.InteropServices.COMException)
        {
            return string.Empty;
        }
    }

    // Zalo is closed only after its marks were seen to follow a real message, and never again once
    // they stop doing so: a changed page must not silence it.
    private async Task ProveZaloCountAsync()
    {
        if (_chatChecking == MiniSite.Zalo)
            return;
        await Task.Delay(TimeSpan.FromSeconds(6));
        if (_isExiting || IsBeingRead(MiniSite.Zalo) || !IsSiteInitialized(MiniSite.Zalo) || GetWebView(MiniSite.Zalo).CoreWebView2 is not { } core)
            return;
        bool readable = await ReadUnreadAsync(MiniSite.Zalo, core) > 0;
        if (IsBeingRead(MiniSite.Zalo) || readable == _settings.ZaloUnreadReadable)
            return;
        _settings.ZaloUnreadReadable = readable;
        _settings.Save();
        AppLogger.Info("NOTIFY", $"Zalo unread marks | readable={readable}");
    }

    private void SetChatRest(bool enabled)
    {
        _settings.ChatRestEnabled = enabled;
        _settings.Save();
        AppLogger.Info("NOTIFY", $"Chat rest | enabled={enabled}");
        if (enabled || _isExiting)
            return;
        _restingChats.Clear();
        _ = EnsureChatAlertSitesReadyAsync();
    }
}
