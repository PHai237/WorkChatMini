using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace WorkChatMini;

// Downloads. Files come from the loopback server, which stops half way until a case says how the
// transfer ends, so no case depends on timing. Everything is saved inside the self-test profile.
public partial class MainWindow
{
    private const long HeldFileBytes = 256 * 1024;

    private IEnumerable<SelfTestCase> DownloadCases() => new SelfTestCase[]
    {
        new("downloads.web-tab", true, VerifyWebTabDownloadSelfTest, 40),
        new("downloads.app-view", true, VerifyAppViewDownloadSelfTest, 40),
        new("downloads.page-kept", true, VerifyDownloadNavigationKeepsPageSelfTest, 40),
        new("downloads.real-failure", false, VerifyRealFailureStillRecoversSelfTest, 40),
        new("downloads.cancel-and-fail", true, VerifyCancelAndFailureSelfTest, 40),
        new("downloads.concurrent", false, VerifyConcurrentDownloadsSelfTest, 40),
        new("downloads.closed-tab", false, VerifyClosedTabDownloadSelfTest, 40),
        new("downloads.link-tab", false, VerifyLinkDownloadSelfTest, 40),
        new("downloads.companion", false, VerifyCompanionDownloadSelfTest, 40),
        new("downloads.renderer-recovery", false, VerifyRecoveryDuringDownloadSelfTest, 40),
        new("downloads.exit-confirm", true, VerifyExitDuringDownloadSelfTest, 40),
        new("downloads.paused", true, VerifyPausedDownloadSelfTest, 60),
        new("downloads.history", false, VerifyDownloadHistoryLimitSelfTest)
    };

    private static string SelfTestDownloadFolder => Path.Combine(AppRuntime.DataDirectory, "Downloads");

    // In an app view or companion the file is asked for by a frame: a script run by the test counts
    // as the user's own action there, and a followed link to another site belongs in a Web tab.
    private async Task<(CoreWebView2DownloadOperation Operation, string Name)> StartHeldDownloadAsync(
        CoreWebView2 core, string tag, bool inFrame = false)
    {
        Directory.CreateDirectory(SelfTestDownloadFolder);
        core.Profile.DefaultDownloadFolderPath = SelfTestDownloadFolder;
        string name = $"wcm-{tag}-{Guid.NewGuid():N}";
        string url = JsonSerializer.Serialize(_selfTestServer!.HeldFileUrl(name));
        await core.ExecuteScriptAsync(inFrame
            ? $"{{const f=document.createElement('iframe');f.hidden=true;f.src={url};document.body.appendChild(f);}}"
            : $"location.href={url}");
        DownloadEntry entry = await WaitForValueAsync(
            () => _downloads.FirstOrDefault(item => item.FileName.StartsWith(name, StringComparison.Ordinal)),
            $"the {tag} download to start");
        await WaitUntilAsync(() => entry.Operation.BytesReceived > 0, $"the {tag} download to receive data");
        return (entry.Operation, name);
    }

    private async Task FinishDownloadAsync(CoreWebView2DownloadOperation operation, string name)
    {
        _selfTestServer!.Finish(name);
        await WaitUntilAsync(() => operation.State == CoreWebView2DownloadState.Completed &&
            !_downloads.Any(item => ReferenceEquals(item.Operation, operation)), $"{name} to complete");
        string path = operation.ResultFilePath;
        Require(path.StartsWith(SelfTestDownloadFolder, StringComparison.OrdinalIgnoreCase) &&
            new FileInfo(path).Length == HeldFileBytes, "The downloaded file is incomplete or in the wrong folder.");
        File.Delete(path);
    }

    private void RequireNoDownloads() => Require(_downloads.Count == 0 && !AnyActiveDownload &&
        _browserTabs.All(tab => tab.ActiveDownloadCount == 0) && GetUpdateBlocker() is null,
        "Download protection or a subscription was left behind.");

    private static bool IsReleased(WebView2 view)
    {
        try { return view.CoreWebView2 is null; }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException) { return true; }
    }

    private static void Click(System.Windows.Controls.Button button) =>
        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    private async Task VerifyWebTabDownloadSelfTest()
    {
        BrowserTabState[] tabs = await OpenSelfTestTabsAsync(2, load: true);
        BrowserTabState tab = tabs[0];
        await ActivateBrowserTabAsync(tab);
        CoreWebView2 core = tab.WebView.CoreWebView2;
        string page = core.Source;
        await MarkPageAsync(core);

        (CoreWebView2DownloadOperation operation, string name) = await StartHeldDownloadAsync(core, "web");
        Require(tab.ActiveDownloadCount == 1 && HasActiveDownload(core) && GetUpdateBlocker() is not null,
            "The download is not protected.");
        Require(DownloadBar.Visibility == Visibility.Visible && DownloadText.Text.Contains(name, StringComparison.Ordinal) &&
            Equals(DownloadActionButton.Content, "Cancel"), $"No progress is shown: {DownloadText.Text}");

        // Another tab, another app, a minimised window and a critical sweep leave it alone.
        await ActivateBrowserTabAsync(tabs[1]);
        await SwitchToSiteAsync(MiniSite.Messenger);
        await ChangeWindowStateAsync(WindowState.Minimized);
        _memoryPressureLevel = MemoryPressureLevel.Critical;
        tab.LastUsedAt = DateTimeOffset.UtcNow - TimeSpan.FromDays(1);
        await RunBrowserTabMemorySweepAsync(DateTimeOffset.UtcNow);
        await HibernateBrowserTabAsync(tab, "selftest-download");
        Require(tab.Initialized && !tab.Hibernated && !tab.Sleeping && !core.IsSuspended &&
            ReferenceEquals(tab.WebView.CoreWebView2, core), "A downloading tab was suspended or released.");
        await ChangeWindowStateAsync(WindowState.Normal);

        string? revealed = null;
        Action<string> reveal = _revealDownload;
        _revealDownload = path => revealed = path;
        try
        {
            string expected = operation.ResultFilePath;
            _selfTestServer!.Finish(name);
            await WaitUntilAsync(() => _downloads.Count == 0, "the download to complete");
            Require(DownloadText.Text.StartsWith("Downloaded ", StringComparison.Ordinal) && revealed is null,
                "Completion was not reported, or the file was acted on by itself.");
            Click(DownloadActionButton);
            Require(revealed == expected && new FileInfo(expected).Length == HeldFileBytes, "Show in folder lost the file.");
            File.Delete(expected);
        }
        finally { _revealDownload = reveal; }

        RequireNoDownloads();
        await RequireUntouchedAsync(core, page, "The downloading tab");
        // Normal memory saving applies again.
        tab.LastUsedAt = DateTimeOffset.UtcNow - TimeSpan.FromDays(1);
        await RunBrowserTabMemorySweepAsync(DateTimeOffset.UtcNow);
        Require(tab.Hibernated, "The finished tab is still held in memory.");
    }

    private async Task VerifyAppViewDownloadSelfTest()
    {
        UseLinkFixtures();
        string facebookPolicy = _settings.FacebookResourcePolicy, zaloPolicy = _settings.ZaloResourcePolicy;
        bool zaloAlerts = _settings.ZaloNotificationsEnabled;
        try
        {
            _settings.FacebookResourcePolicy = _settings.ZaloResourcePolicy = nameof(ResourcePolicy.Aggressive);
            _settings.ZaloNotificationsEnabled = false;
            CoreWebView2 facebook = await OpenFixtureAppAsync(MiniSite.Facebook);
            WebView2 facebookView = FacebookWebView;
            string facebookPage = facebook.Source;
            (CoreWebView2DownloadOperation first, string firstName) = await StartHeldDownloadAsync(facebook, "facebook", inFrame: true);
            CoreWebView2 zalo = await OpenFixtureAppAsync(MiniSite.Zalo);
            (CoreWebView2DownloadOperation second, string secondName) = await StartHeldDownloadAsync(zalo, "zalo", inFrame: true);
            Require(HasActiveDownload(MiniSite.Facebook) && HasActiveDownload(MiniSite.Zalo) &&
                GetUpdateBlocker() is not null, "An app view download is not tracked.");

            await SwitchToSiteAsync(MiniSite.Messenger);
            _memoryPressureLevel = MemoryPressureLevel.Critical;
            AgeSites(MiniSite.Facebook, MiniSite.Zalo);
            await RunMemorySaverSweepAsync();
            HibernateFacebook("selftest-download");
            Require(ReferenceEquals(FacebookWebView, facebookView) && !_hibernatedSites.Contains(MiniSite.Facebook) &&
                !facebook.IsSuspended && !zalo.IsSuspended && !_sleepingSites.Contains(MiniSite.Zalo),
                "A downloading app view was suspended or released.");

            await SwitchToSiteAsync(MiniSite.Facebook);
            await RequireUntouchedAsync(facebook, facebookPage, "Facebook during its download");
            await RequireHealthyAsync(MiniSite.Facebook);
            await SwitchToSiteAsync(MiniSite.Messenger);
            await FinishDownloadAsync(first, firstName);
            await FinishDownloadAsync(second, secondName);
            RequireNoDownloads();

            AgeSites(MiniSite.Facebook, MiniSite.Zalo);
            await RunMemorySaverSweepAsync();
            Require(_hibernatedSites.Contains(MiniSite.Facebook) && zalo.IsSuspended == _sleepingSites.Contains(MiniSite.Zalo),
                "Memory saving did not resume after the downloads.");
            SelfTestNote($"zaloSuspendedAfterwards={zalo.IsSuspended}");
        }
        finally
        {
            _settings.FacebookResourcePolicy = facebookPolicy;
            _settings.ZaloResourcePolicy = zaloPolicy;
            _settings.ZaloNotificationsEnabled = zaloAlerts;
        }
    }

    private void AgeSites(params MiniSite[] sites)
    {
        foreach (MiniSite site in sites)
        {
            _lastSiteUsedAt[site] = DateTimeOffset.UtcNow - TimeSpan.FromHours(2);
            _nextSuspendAttemptAt[site] = DateTimeOffset.MinValue;
        }
    }

    // The reported Discord reset: a link in the same window that turns out to be a file.
    private async Task VerifyDownloadNavigationKeepsPageSelfTest()
    {
        UseLinkFixtures();
        CoreWebView2 discord = await OpenFixtureAppAsync(MiniSite.Discord);
        string home = discord.Source;
        bool active = _discordCallActive;
        DateTimeOffset until = _discordCallProtectionUntilUtc;
        var completions = new List<(bool Success, CoreWebView2WebErrorStatus Status)>();
        void Completed(object? _, CoreWebView2NavigationCompletedEventArgs e) => completions.Add((e.IsSuccess, e.WebErrorStatus));
        discord.NavigationCompleted += Completed;
        try
        {
            _discordCallActive = true;
            _discordCallProtectionUntilUtc = DateTimeOffset.MaxValue;
            int navigations = NavigationsOf(discord);
            await ClickLinkAsync(discord, "https://cdn.discordapp.com/attachments/1/2/wcm-fixture.bin");
            await WaitUntilAsync(() => completions.Count == 1, "the navigation to end");
            await WaitUntilAsync(() => _downloads.Count == 0 &&
                DownloadText.Text.StartsWith("Downloaded wcm-fixture", StringComparison.Ordinal), "the attachment");
            Require(!completions[0].Success, "This runtime no longer reports a download navigation as failed.");
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            await RequireHealthyAsync(MiniSite.Discord);
            Require(_discordCallActive, "A file link reset the call signal.");
            await RequireUntouchedAsync(discord, home, "Discord after a file link");
            Require(NavigationsOf(discord) == navigations + 1, "The view was navigated again.");

            // A navigation the page itself abandons is not a failure either.
            await discord.ExecuteScriptAsync("location.href='https://discord.com/channels/abandoned';window.stop()");
            await WaitUntilAsync(() => completions.Count == 2, "the abandoned navigation to end");
            Require(!completions[1].Success, "The navigation was not abandoned.");
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            await RequireHealthyAsync(MiniSite.Discord);
            await RequireUntouchedAsync(discord, home, "Discord after an abandoned navigation");
        }
        finally
        {
            discord.NavigationCompleted -= Completed;
            _discordCallActive = active;
            _discordCallProtectionUntilUtc = until;
        }
    }

    // A page that really fails to load still shows an error page and is retried.
    private async Task VerifyRealFailureStillRecoversSelfTest()
    {
        UseLinkFixtures();
        CoreWebView2 discord = await OpenFixtureAppAsync(MiniSite.Discord);
        await discord.ExecuteScriptAsync("location.href='https://discord.com/wcm-server-error'");
        await WaitUntilAsync(() => _recoveryAttempts[MiniSite.Discord] > 0, "recovery after a real failure", 20000);
        Require(_siteHealth[MiniSite.Discord].State is "Recovering" or "Error", "A real failure was reported as healthy.");
        ResetSiteRecovery(MiniSite.Discord);
    }

    private async Task VerifyCancelAndFailureSelfTest()
    {
        // Two tabs: a second file from one page would wait for the browser's own permission prompt.
        BrowserTabState[] tabs = await OpenSelfTestTabsAsync(2, load: true);
        await ActivateBrowserTabAsync(tabs[0]);
        CoreWebView2 core = tabs[0].WebView.CoreWebView2;
        string page = core.Source;
        await MarkPageAsync(core);

        (CoreWebView2DownloadOperation canceled, _) = await StartHeldDownloadAsync(core, "cancel");
        Click(DownloadActionButton);
        await WaitUntilAsync(() => _downloads.Count == 0, "the canceled download to be released");
        Require(canceled.State == CoreWebView2DownloadState.Interrupted &&
            DownloadText.Text.StartsWith("Download canceled", StringComparison.Ordinal) &&
            DownloadActionButton.Visibility != Visibility.Visible, $"Cancel was reported as: {DownloadText.Text}");
        RequireNoDownloads();

        await RequireUntouchedAsync(core, page, "The tab after a canceled download");
        await ActivateBrowserTabAsync(tabs[1]);
        CoreWebView2 other = tabs[1].WebView.CoreWebView2;
        (CoreWebView2DownloadOperation broken, string name) = await StartHeldDownloadAsync(other, "broken");
        _selfTestServer!.Break(name);
        // The browser may retry on its own before it gives up; nothing may stay held afterwards.
        var operations = new List<CoreWebView2DownloadOperation> { broken };
        void Retried(object? _, CoreWebView2DownloadStartingEventArgs e) => operations.Add(e.DownloadOperation);
        other.DownloadStarting += Retried;
        try
        {
            await WaitUntilAsync(() => !AnyActiveDownload, "the broken download to be released", 15000);
        }
        finally
        {
            other.DownloadStarting -= Retried;
            SelfTestNote($"operations={operations.Count}; " + string.Join(" ", operations.Select(item =>
                $"[{item.State}/{item.InterruptReason}/{item.CanResume}/{item.BytesReceived}/same={ReferenceEquals(item, broken)}]")) +
                $" entries={_downloads.Count}/{_downloads.Count(item => item.Active)}");
        }
        broken = operations[^1];
        Require(broken.State == CoreWebView2DownloadState.Interrupted &&
            DownloadText.Text.StartsWith("Download failed", StringComparison.Ordinal) &&
            tabs[1].ActiveDownloadCount == 0 && GetUpdateBlocker() is null, $"Failure was reported as: {DownloadText.Text}");
        SelfTestNote($"reason={broken.InterruptReason}; resumable={broken.CanResume}");
        Require(_downloads.Count <= 1 && operations.Count >= 1,
            "Operations the browser replaced while retrying are still held.");
        ForgetDownloads(other);
        RequireNoDownloads();
    }

    private async Task VerifyConcurrentDownloadsSelfTest()
    {
        UseLinkFixtures();
        BrowserTabState[] tabs = await OpenSelfTestTabsAsync(2, load: true);
        CoreWebView2 one = tabs[0].WebView.CoreWebView2;
        await ActivateBrowserTabAsync(tabs[1]);
        CoreWebView2 two = tabs[1].WebView.CoreWebView2;
        CoreWebView2 discord = await OpenFixtureAppAsync(MiniSite.Discord);

        var first = await StartHeldDownloadAsync(one, "one");
        var second = await StartHeldDownloadAsync(two, "two");
        var third = await StartHeldDownloadAsync(discord, "three", inFrame: true);
        Require(_downloads.Count == 3 && DownloadText.Text.Contains("(+2 more)", StringComparison.Ordinal),
            $"Three downloads are not all shown: {DownloadText.Text}");

        await FinishDownloadAsync(second.Operation, second.Name);
        Require(HasActiveDownload(one) && !HasActiveDownload(two) && HasActiveDownload(MiniSite.Discord) &&
            tabs[0].ActiveDownloadCount == 1 && tabs[1].ActiveDownloadCount == 0 &&
            DownloadText.Text.StartsWith("Downloading ", StringComparison.Ordinal),
            "Protection is not held per view.");
        await FinishDownloadAsync(first.Operation, first.Name);
        await FinishDownloadAsync(third.Operation, third.Name);
        RequireNoDownloads();
    }

    private async Task VerifyClosedTabDownloadSelfTest()
    {
        BrowserTabState[] tabs = await OpenSelfTestTabsAsync(2, load: true);
        BrowserTabState tab = tabs[1];
        await ActivateBrowserTabAsync(tab);
        WebView2 view = tab.WebView;
        var download = await StartHeldDownloadAsync(view.CoreWebView2, "closed");
        await CloseBrowserTabAsync(tab);
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Require(!_browserTabs.Contains(tab) && !IsReleased(view) && AnyActiveDownload,
            "Closing the tab ended its download.");
        // What keeping the view costs, measured against the same shell once it is gone.
        await Task.Delay(1500);
        ResourceSnapshot held = await CaptureResourceSnapshotOffUiAsync();
        await FinishDownloadAsync(download.Operation, download.Name);
        await WaitUntilAsync(() => IsReleased(view), "the closed tab to be released");
        await Task.Delay(2500);
        ResourceSnapshot released = await CaptureResourceSnapshotOffUiAsync();
        SelfTestNote($"heldMiB={held.AppPrivateMiB:0}; releasedMiB={released.AppPrivateMiB:0}; " +
            $"processes={held.WebViewProcessCount}->{released.WebViewProcessCount}; " +
            $"complete={held.IsComplete && released.IsComplete}");
        RequireNoDownloads();
    }

    private async Task VerifyLinkDownloadSelfTest()
    {
        UseLinkFixtures();
        CoreWebView2 discord = await OpenFixtureAppAsync(MiniSite.Discord);
        string home = discord.Source;
        Directory.CreateDirectory(SelfTestDownloadFolder);
        discord.Profile.DefaultDownloadFolderPath = SelfTestDownloadFolder;
        string name = $"wcm-link-{Guid.NewGuid():N}";
        await OpenWindowAsync(discord, _selfTestServer!.HeldFileUrl(name));
        await WaitUntilAsync(() => AnyActiveDownload && _activeSite == MiniSite.Discord &&
            _browserTabs.All(tab => !tab.OpenedForLink), "the file link to leave the user in Discord");
        CoreWebView2DownloadOperation operation = _downloads.Single().Operation;
        Require(DownloadBar.Visibility == Visibility.Visible, "A download from a hidden view shows nothing.");
        await FinishDownloadAsync(operation, name);
        await RequireUntouchedAsync(discord, home, "Discord after a file link");
        await RequireHealthyAsync(MiniSite.Discord);
        RequireNoDownloads();

        // The same from a view nobody can see, when the line drops and the browser retries.
        string broken = $"wcm-link-broken-{Guid.NewGuid():N}";
        await OpenWindowAsync(discord, _selfTestServer!.HeldFileUrl(broken));
        DownloadEntry entry = await WaitForValueAsync(() => _downloads.FirstOrDefault(), "the second file link");
        await WaitUntilAsync(() => entry.Operation.BytesReceived > 0 &&
            _browserTabs.All(tab => !tab.OpenedForLink), "the second file link to leave its tab");
        _selfTestServer!.Break(broken);
        await WaitUntilAsync(() => !AnyActiveDownload, "the broken file link to be released", 15000);
        Require(_downloads.Count <= 1 && DownloadText.Text.StartsWith("Download failed", StringComparison.Ordinal),
            $"A failure in a hidden view was lost: {_downloads.Count} held, '{DownloadText.Text}'.");
        // The tab behind the link is released by itself, and the report outlives it.
        await WaitUntilAsync(() => _downloads.Count == 0, "the broken file link to be forgotten", 15000);
        Require(DownloadBar.Visibility == Visibility.Visible &&
            DownloadText.Text.StartsWith("Download failed", StringComparison.Ordinal) &&
            DownloadActionButton.Visibility != Visibility.Visible,
            $"The failure vanished with its tab: '{DownloadText.Text}'.");
        RequireNoDownloads();
    }

    private async Task VerifyCompanionDownloadSelfTest()
    {
        UseLinkFixtures();
        WorkChatCompanionWindow companion = CreateCompanion(MiniSite.Discord, new Uri("https://discord.com/app"));
        bool closed = false;
        companion.Closed += (_, _) => closed = true;
        try
        {
            companion.Show();
            await companion.InitializeAsync();
            CoreWebView2 core = await WaitForValueAsync(() => _companionCores.Keys.FirstOrDefault(item =>
                item.DocumentTitle.StartsWith("WCM discord.com", StringComparison.Ordinal)), "the companion page");
            var download = await StartHeldDownloadAsync(core, "companion", inFrame: true);
            companion.Close();
            Require(!closed && !companion.IsVisible && AnyActiveDownload && GetUpdateBlocker() is not null,
                "Closing the companion ended its download.");
            await FinishDownloadAsync(download.Operation, download.Name);
            await WaitUntilAsync(() => closed, "the companion to close after its download");
            Require(_companionCores.Count == 0, "The closed companion is still tracked.");
            RequireNoDownloads();
        }
        finally
        {
            if (!closed)
            {
                foreach (CoreWebView2 core in _companionCores.Keys.ToArray())
                    ForgetDownloads(core);
                companion.Close();
            }
        }
    }

    private async Task VerifyRecoveryDuringDownloadSelfTest()
    {
        BrowserTabState tab = (await OpenSelfTestTabsAsync(1, load: true))[0];
        WebView2 old = tab.WebView;
        var download = await StartHeldDownloadAsync(old.CoreWebView2, "recovery");
        await RecreateBrowserTabAfterFailureAsync(tab, "selftest");
        Require(!ReferenceEquals(tab.WebView, old) && tab.Initialized && !IsReleased(old) && AnyActiveDownload,
            "Replacing a failed tab ended its download or was held up by it.");
        await FinishDownloadAsync(download.Operation, download.Name);
        await WaitUntilAsync(() => IsReleased(old), "the replaced view to be released");
        RequireNoDownloads();
    }
}
