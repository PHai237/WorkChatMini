using System.IO;
using Microsoft.Web.WebView2.Core;
using ToggleButton = System.Windows.Controls.Primitives.ToggleButton;
using WpfButtonBase = System.Windows.Controls.Primitives.ButtonBase;

namespace WorkChatMini;

// Data safety, security and end-to-end journeys. Everything stays inside the isolated profile.
public partial class MainWindow
{
    private IEnumerable<SelfTestCase> DataCases() => new SelfTestCase[]
    {
        new("data.settings-recovery", true, () => Task.Run(() =>
        {
            SettingsPersistenceSelfTest.Verify();
            SelfTestNote($"scenarios={SettingsPersistenceSelfTest.ScenarioCount}");
        }), 60),
        new("data.history-corrupt", true, () => { BrowserHistoryStore.VerifyCorruptFileProtection(); return Task.CompletedTask; }),
        new("data.benchmark-csv-privacy", true, ResourceBenchmarkSelfTest.VerifyAsync),
        new("data.crash-marker-on-change", false, VerifyCrashMarkerOnChangeSelfTest),
        new("data.session-end-close", true, VerifySessionEndClosePolicySelfTest)
    };

    private IEnumerable<SelfTestCase> SecurityCases() => new SelfTestCase[]
    {
        new("security.uri-policy", true, VerifyPageUriPolicySelfTest),
        new("security.popup-blocked", true, VerifyPinnedPopupBlockingSelfTest),
        new("security.alert-origins", true, VerifyAlertOriginSelfTest),
        new("security.vencord-manifest", true, VerifyVencordSettingsSelfTest),
        new("security.update-feed", true, AppUpdateSelfTest.RunAsync)
    };

    private IEnumerable<SelfTestCase> EndToEndCases() => new SelfTestCase[]
    {
        new("e2e.browse-and-restore", false, VerifyBrowseAndRestoreSelfTest, 60),
        new("e2e.settings-persist", false, VerifySettingsPersistJourneySelfTest)
    };

    // Files left by the Reading Hub and AI Story. Self-test data directory only.
    private static IReadOnlyDictionary<string, byte[]> SeedRetiredFeatureData()
    {
        if (!AppRuntime.IsSelfTest)
            throw new InvalidOperationException("Seeding is only allowed in the isolated self-test profile.");
        var seeded = new Dictionary<string, byte[]>();
        foreach ((string relative, string content) in new[]
        {
            (Path.Combine("Reading", "library.json"), "{\"Books\":[{\"Title\":\"Left by an older version\"}]}"),
            (Path.Combine("AI", "story.json"), "{\"Story\":\"Left by an older version\"}")
        })
        {
            string path = Path.Combine(AppRuntime.DataDirectory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (!File.Exists(path))
                File.WriteAllText(path, content);
            seeded[path] = File.ReadAllBytes(path);
        }
        return seeded;
    }

    private static Task VerifyRetiredFeatureData(IReadOnlyDictionary<string, byte[]> seeded)
    {
        foreach ((string path, byte[] bytes) in seeded)
        {
            string[] files = Directory.GetFiles(Path.GetDirectoryName(path)!);
            Require(files.Length == 1 && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes),
                $"Data left by a retired feature changed: {Path.GetFileName(path)}.");
        }
        return Task.CompletedTask;
    }

    private Task VerifyAlertOriginSelfTest()
    {
        Require(IsNotificationPermissionBlocked(CoreWebView2PermissionKind.Notifications) &&
            ChatAlertOriginMatches(MiniSite.Messenger, "https://www.messenger.com/t/123") &&
            ChatAlertOriginMatches(MiniSite.Discord, "https://discord.com/app") &&
            ChatAlertOriginMatches(MiniSite.Zalo, "https://chat.zalo.me/"), "A real chat origin is no longer accepted.");
        Require(!ChatAlertOriginMatches(MiniSite.Messenger, "https://messenger.com.evil.test/") &&
            !ChatAlertOriginMatches(MiniSite.Discord, "http://discord.com/app") &&
            !ChatAlertOriginMatches(MiniSite.Discord, "https://discord.com.evil.test/") &&
            !ChatAlertOriginMatches(MiniSite.Facebook, "https://facebook.com/") &&
            !ChatAlertOriginMatches(MiniSite.YouTube, "https://youtube.com/"), "An untrusted origin may raise alerts.");
        return Task.CompletedTask;
    }

    // Browse, pin, save, forget everything in memory, then rebuild Web from the file on disk.
    private async Task VerifyBrowseAndRestoreSelfTest()
    {
        BrowserTabState[] tabs = await OpenSelfTestTabsAsync(2, load: true);
        string pinnedUrl = tabs[1].Url, otherUrl = tabs[0].Url;
        tabs[1].Pinned = true;
        EnsureBrowserHistoryReady();
        await WaitUntilAsync(() => _browserHistory!.Search("page", 10).Count >= 2, "the visits to reach history");
        PersistBrowserTabs();
        AppSettings.FlushPendingWrites(TimeSpan.FromSeconds(5));
        AppSettings saved = AppSettings.Load();
        int pinnedIndex = saved.BrowserTabUrls.IndexOf(pinnedUrl);
        Require(saved.BrowserTabUrls.Contains(otherUrl) && pinnedIndex >= 0 && saved.BrowserTabPinned[pinnedIndex],
            "Open tabs or the pin were not written to disk.");

        DisposeSelfTestBrowser();
        _settings.BrowserTabUrls = saved.BrowserTabUrls;
        _settings.BrowserTabPinned = saved.BrowserTabPinned;
        _settings.BrowserActiveTabIndex = saved.BrowserActiveTabIndex;
        _activeSite = MiniSite.Messenger;
        await SwitchToSiteAsync(MiniSite.Web);
        Require(_browserTabs.Count == saved.BrowserTabUrls.Count && _activeBrowserTab is not null &&
            _activeBrowserTab.Url == pinnedUrl && _activeBrowserTab.Pinned, "Web was not rebuilt from the saved tabs.");
        Require(_browserTabs.Count(tab => tab.Initialized) == 1, "Restoring tabs must load only the active one.");
        await WaitForPageAsync(_activeBrowserTab!);
        _browserHistory!.Clear();
    }

    private Task VerifySettingsPersistJourneySelfTest()
    {
        void Choose(bool value)
        {
            ShowSettingsPage("playback");
            ToggleButton toggle = _settingsFlyoutRows!.Children.OfType<ToggleButton>()
                .Single(item => item.Content as string == "Fast app switching");
            toggle.IsChecked = value;
            toggle.RaiseEvent(new System.Windows.RoutedEventArgs(WpfButtonBase.ClickEvent));
            AppSettings.FlushPendingWrites(TimeSpan.FromSeconds(5));
            Require(AppSettings.Load().FastAppSwitchingEnabled == value, $"The choice '{value}' did not reach the file.");
        }
        EnsureSettingsFlyout();
        Choose(true);
        Choose(false);
        return Task.CompletedTask;
    }
}
