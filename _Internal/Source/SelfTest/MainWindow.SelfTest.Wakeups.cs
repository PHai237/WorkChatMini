using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace WorkChatMini;

// Idle cost guards: the crash marker is written only when its context changes, KeepAlive
// chat views wait before dropping to the Low memory target, and closed companion windows
// release their renderer and managed objects.
public partial class MainWindow
{
    private const int CompanionReleaseCycles = 5;

    // An unchanged context writes nothing; rapid changes coalesce into one write that holds
    // the newest context. The marker keeps its meaning for unclean-exit recovery.
    private async Task VerifyCrashMarkerOnChangeSelfTest()
    {
        string marker = Path.Combine(AppRuntime.DataDirectory, "running-session.json");
        string tag = $"selftest-marker-{Environment.TickCount64}";
        TimeSpan quiet = CrashDiagnostics.MarkerFlushDelay + TimeSpan.FromSeconds(1);

        int start = CrashDiagnostics.MarkerWriteCount;
        CrashDiagnostics.UpdateContext("SelfTest", string.Empty, tag + "-a");
        await WaitUntilAsync(() => CrashDiagnostics.MarkerWriteCount > start, "the marker to record a new context", 6000);
        Require(ReadMarkerAction(marker) == tag + "-a", "The marker does not hold the latest context.");

        int afterFirst = CrashDiagnostics.MarkerWriteCount;
        for (int i = 0; i < 50; i++)
            CrashDiagnostics.UpdateContext("SelfTest", string.Empty, tag + "-a");
        // Proving that nothing is written needs a quiet period longer than the flush delay.
        await Task.Delay(quiet);
        Require(CrashDiagnostics.MarkerWriteCount == afterFirst,
            $"An unchanged context was written {CrashDiagnostics.MarkerWriteCount - afterFirst} time(s).");

        CrashDiagnostics.UpdateContext("SelfTest", string.Empty, tag + "-b");
        CrashDiagnostics.UpdateContext("SelfTest", string.Empty, tag + "-c");
        await WaitUntilAsync(() => CrashDiagnostics.MarkerWriteCount > afterFirst, "the changed context to be written", 6000);
        await Task.Delay(quiet);
        Require(CrashDiagnostics.MarkerWriteCount == afterFirst + 1,
            $"Two quick changes took {CrashDiagnostics.MarkerWriteCount - afterFirst} writes instead of one.");
        Require(ReadMarkerAction(marker) == tag + "-c", "The coalesced write lost the newest context.");
        SelfTestNote($"markerWrites={CrashDiagnostics.MarkerWriteCount - start} for 52 updates");
    }

    private static string? ReadMarkerAction(string path) =>
        JsonSerializer.Deserialize<CrashContextState>(File.ReadAllText(path))?.LastAction;

    // Normal applies at once; Low only after the hold, or at once under memory pressure.
    private Task VerifyKeepAliveLowHoldSelfTest()
    {
        TimeSpan hold = KeepAliveMemoryTargetPolicy.LowTargetHold;
        DateTimeOffset left = DateTimeOffset.UnixEpoch.AddDays(1);
        static bool Low(bool normal, bool pressure, DateTimeOffset? since, DateTimeOffset now) =>
            KeepAliveMemoryTargetPolicy.UseLowTarget(normal, pressure, since, now);

        Require(hold >= TimeSpan.FromMinutes(1), "The Low hold is too short to stop switch churn.");
        Require(!Low(false, false, left, left), "Low applied the moment the view left the foreground.");
        Require(!Low(false, false, left, left + hold - TimeSpan.FromSeconds(1)), "Low applied before the hold ended.");
        Require(Low(false, false, left, left + hold), "Low did not apply after the hold.");
        Require(!Low(false, false, null, left + hold), "Low applied without a recorded background time.");
        Require(Low(false, true, left, left), "Memory pressure did not apply Low at once.");
        Require(!Low(true, true, left - hold, left), "Foreground, a call or a download lost the Normal target.");

        // Views that do not exist keep no background timestamps.
        ApplyKeepAliveMemoryTargets();
        MiniSite[] stale = _keepAliveBackgroundSince.Keys.Where(site => !IsSiteInitialized(site)).ToArray();
        Require(stale.Length == 0, $"Background time kept for views that do not exist: {string.Join(", ", stale)}.");
        return Task.CompletedTask;
    }

    // The memory request works on a real page without disturbing it, and never on the page in front.
    private async Task VerifyBackgroundTidySelfTest()
    {
        UseLinkFixtures();
        await OpenFixtureAppAsync(MiniSite.Messenger);
        CoreWebView2 core = await OpenFixtureAppAsync(MiniSite.Zalo);
        await SwitchToSiteAsync(MiniSite.Zalo);
        Require(!MayTidy(MiniSite.Zalo), "The page in front may be tidied.");
        await SwitchToSiteAsync(MiniSite.Messenger);
        core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
        Require(!MayTidy(MiniSite.Zalo), "A page that has only just left the front may be tidied.");
        core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
        Require(MayTidy(MiniSite.Zalo), "A settled background page may not be tidied.");
        await core.ExecuteScriptAsync("window.tidyMark = 7");
        Require(await TidySiteAsync(MiniSite.Zalo), "The browser refused the memory request.");
        Require(await core.ExecuteScriptAsync("window.tidyMark") == "7", "The page was reloaded by the memory request.");
    }

    // Opening and closing companion windows leaves nothing tracked, no extra renderer and no
    // reachable window objects (the window closed last may still be held briefly by WPF).
    private async Task VerifyCompanionReleaseSelfTest()
    {
        UseLinkFixtures();
        int renderersBefore = CountWebViewRenderers();
        var windows = new List<WeakReference>();
        for (int round = 0; round < CompanionReleaseCycles; round++)
            windows.Add(await OpenAndCloseCompanionAsync());

        Require(_companionCores.Count == 0 && _companions.Count == 0,
            $"Closed companions are still tracked: cores={_companionCores.Count}, windows={_companions.Count}.");
        await WaitUntilAsync(() => CountWebViewRenderers() <= renderersBefore, "companion renderers to exit", 15000);
        // The fixtures record each navigation's CoreWebView2, which holds the window through its
        // event handlers. Only the harness keeps that list, so drop it before checking.
        _fixtureNavigations.Clear();
        _fixtureFrames.Clear();
        _fixtureLaunches.Clear();
        int alive = CompanionReleaseCycles;
        try
        {
            await WaitUntilAsync(() =>
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                alive = windows.Count(item => item.IsAlive);
                return alive <= 1;
            }, "closed companion windows to be collected", 10000);
        }
        catch (InvalidOperationException)
        {
            throw new InvalidOperationException($"{alive} of {CompanionReleaseCycles} closed companion windows are still reachable.");
        }
        SelfTestNote($"cycles={CompanionReleaseCycles} renderersBefore={renderersBefore} alive={alive}");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private async Task<WeakReference> OpenAndCloseCompanionAsync()
    {
        WorkChatCompanionWindow companion = CreateCompanion(MiniSite.Discord, new Uri("https://discord.com/app"));
        bool closed = false;
        companion.Closed += (_, _) => closed = true;
        try
        {
            companion.Show();
            await companion.InitializeAsync();
            await WaitForValueAsync(() => _companionCores.Keys.FirstOrDefault(item =>
                item.DocumentTitle.StartsWith("WCM discord.com", StringComparison.Ordinal)), "the companion page");
        }
        finally
        {
            companion.Close();
        }
        await WaitUntilAsync(() => closed, "the companion window to close");
        return new WeakReference(companion);
    }

    private int CountWebViewRenderers() =>
        _webEnvironment?.GetProcessInfos().Count(info => info.Kind == CoreWebView2ProcessKind.Renderer) ?? 0;
}
