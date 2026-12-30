using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace WorkChatMini;

// WebView resource lifecycle and the performance guards that keep sampling and idling cheap.
public partial class MainWindow
{
    private bool _selfTestHoverAttached;

    private IEnumerable<SelfTestCase> ResourceCases() => new SelfTestCase[]
    {
        new("resource.hover-creates-nothing", true, VerifyHoverPrewarmSelfTest),
        new("resource.sleep-sync-backoff", true, VerifySleepSyncBackoffSelfTest),
        new("resource.unmeasured-never-lowers", true, VerifyUnmeasuredProcessSelfTest),
        new("resource.unreadable-process", false, () => Task.Run(VerifyRealUnreadableProcess)),
        new("resource.suspend-resume", false, VerifySuspendResumeSelfTest),
        new("resource.hibernate-restore", false, VerifyHibernateRestoreSelfTest),
        new("resource.hibernate-guards", false, VerifyHibernateGuardsSelfTest),
        new("resource.crash-recovery", false, VerifyCrashRecoverySelfTest),
        new("resource.closed-tabs-release", false, VerifyClosedTabsReleaseSelfTest, 40),
        new("resource.cpu-baselines", false, VerifyCpuBaselineSelfTest),
        new("resource.keepalive-low-hold", true, VerifyKeepAliveLowHoldSelfTest),
        new("resource.companion-release", false, VerifyCompanionReleaseSelfTest, 90),
        new("resource.idle-release-policy", true, VerifyIdleReleasePolicySelfTest),
        new("resource.youtube-release", false, VerifyYouTubeReleaseSelfTest, 45),
        new("resource.chat-rest-policy", true, VerifyChatRestPolicySelfTest),
        new("resource.lock", false, VerifyLockSelfTest, 60),
        new("resource.keep-on", false, VerifyKeepOnSelfTest, 60),
        new("resource.chat-rest", false, VerifyChatRestSelfTest, 150),
        new("resource.youtube-renew", false, VerifyYouTubeRenewSelfTest, 45),
        new("resource.hidden-web-restore", false, VerifyHiddenWebRestoreSelfTest, 45)
    };

    private IEnumerable<SelfTestCase> PerformanceCases() => new SelfTestCase[]
    {
        new("performance.counter-equivalence", false, VerifyCounterEquivalenceSelfTest),
        new("performance.counter-cost", false, VerifyCounterCostSelfTest),
        new("performance.heartbeat-disarmed", false, VerifyIdleHeartbeatSelfTest, 75)
    };

    // Hover and press must not create a WebView unless Fast app switching is on.
    private Task VerifyHoverPrewarmSelfTest()
    {
        MiniSite[] sites = { MiniSite.Messenger, MiniSite.Facebook, MiniSite.YouTube, MiniSite.Discord, MiniSite.Zalo };
        Require(!new AppSettings().FastAppSwitchingEnabled, "Fast app switching must be off by default.");

        void Raise(UIElement element, RoutedEvent routed) =>
            element.RaiseEvent(new System.Windows.Input.MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = routed });
        void Press(UIElement element) => element.RaiseEvent(
            new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
            { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent });
        void ExpectUntouched(MiniSite site, string moment) =>
            Require(_intentPrewarmSites.Count == 0 && _siteInitializationTasks.Count == 0 && !IsSiteInitialized(site),
                $"{moment} created an app: {site}.");

        if (!_selfTestHoverAttached)
        {
            AttachSmartWakeHoverHandlers();
            _selfTestHoverAttached = true;
        }
        foreach (MiniSite site in sites)
        {
            foreach (UIElement target in new UIElement[] { GetSiteButton(site), GetSiteMenuItem(site) })
            {
                Raise(target, Mouse.MouseEnterEvent);
                Require(!_smartWakeHoverTimer.IsEnabled, $"Hover scheduled app creation: {site}.");
                Press(target);
                ExpectUntouched(site, "Hover or press");
                Raise(target, Mouse.MouseLeaveEvent);
            }
        }

        _hibernatedSites.Add(MiniSite.Facebook);
        Raise(GetSiteButton(MiniSite.Facebook), Mouse.MouseEnterEvent);
        Press(GetSiteButton(MiniSite.Facebook));
        Require(!_smartWakeHoverTimer.IsEnabled, "Hover scheduled restoring a hibernated app.");
        ExpectUntouched(MiniSite.Facebook, "Hovering a hibernated app");
        _hibernatedSites.Remove(MiniSite.Facebook);

        // Smart Wake for an app that already exists and sleeps is unchanged.
        _sleepingSites.Add(MiniSite.Zalo);
        Raise(GetSiteButton(MiniSite.Zalo), Mouse.MouseEnterEvent);
        Require(_smartWakeHoverTimer.IsEnabled && _smartWakeHoverTimer.Interval == SmartWakeHoverDelay,
            "Smart Wake no longer resumes a sleeping app on hover.");
        Raise(GetSiteButton(MiniSite.Zalo), Mouse.MouseLeaveEvent);
        _sleepingSites.Remove(MiniSite.Zalo);

        // Opted in: hover arms the creation timer, leaving cancels it, memory pressure blocks it.
        _settings.FastAppSwitchingEnabled = true;
        Raise(GetSiteButton(MiniSite.YouTube), Mouse.MouseEnterEvent);
        Require(_smartWakeHoverTimer.IsEnabled && _smartWakeHoverSite == MiniSite.YouTube &&
            _smartWakeHoverTimer.Interval == IntentPrewarmHoverDelay, "Fast app switching did not schedule a prewarm.");
        Raise(GetSiteButton(MiniSite.YouTube), Mouse.MouseLeaveEvent);
        Require(!_smartWakeHoverTimer.IsEnabled, "Leaving the icon did not cancel the prewarm.");
        _memoryPressureLevel = MemoryPressureLevel.Elevated;
        Raise(GetSiteButton(MiniSite.YouTube), Mouse.MouseEnterEvent);
        Press(GetSiteButton(MiniSite.YouTube));
        Require(!_smartWakeHoverTimer.IsEnabled, "Fast app switching ignored memory pressure.");
        ExpectUntouched(MiniSite.YouTube, "Prewarm under memory pressure");

        ShowSettingsPage("playback");
        var toggle = _settingsFlyoutRows?.Children.OfType<System.Windows.Controls.Primitives.ToggleButton>()
            .SingleOrDefault(item => item.Content as string == "Fast app switching");
        Require(toggle?.IsChecked == true, "Settings does not show the real Fast app switching state.");
        return Task.CompletedTask;
    }

    private Task VerifySleepSyncBackoffSelfTest()
    {
        const MiniSite site = MiniSite.Discord;
        int originalStep = _sleepingSyncBackoffStep[site];
        try
        {
            _memoryPressureLevel = MemoryPressureLevel.Critical;
            Require(GetSleepingMessageSyncInterval(site) == TimeSpan.FromMinutes(30), "Critical memory must sync least often.");
            _memoryPressureLevel = MemoryPressureLevel.Normal;
            var cadence = new TimeSpan[3];
            for (int step = 0; step < cadence.Length; step++)
            {
                _sleepingSyncBackoffStep[site] = step;
                cadence[step] = GetSleepingMessageSyncInterval(site);
            }
            Require(cadence[0] <= cadence[1] && cadence[1] < cadence[2] && cadence[2] <= TimeSpan.FromMinutes(30),
                $"Unexpected sync cadence: {string.Join("/", cadence.Select(item => item.TotalMinutes))} minutes.");
        }
        finally { _sleepingSyncBackoffStep[site] = originalStep; }
        return Task.CompletedTask;
    }

    // A process that is alive but unreadable must never lower the totals or the pressure level.
    private Task VerifyUnmeasuredProcessSelfTest()
    {
        const long MiB = 1048576L;
        const int host = 10, ok = 11, gone = 12, denied = 13;
        var plan = new ResourceCapturePlan
        {
            HostProcessId = host,
            WebViewProcesses = new[]
            {
                new ResourceProcessDescriptor(ok, "Renderer"),
                new ResourceProcessDescriptor(gone, "Renderer"),
                new ResourceProcessDescriptor(denied, "Gpu")
            }
        };
        ProcessReadStatus Reader(int id, out ProcessCounterSample sample)
        {
            sample = id switch
            {
                host => new ProcessCounterSample(60 * MiB, 40 * MiB, 5),
                ok => new ProcessCounterSample(100 * MiB, 80 * MiB, 7),
                _ => default
            };
            return id == gone ? ProcessReadStatus.Exited
                : id == denied ? ProcessReadStatus.Unreadable : ProcessReadStatus.Ok;
        }
        Dictionary<int, ProcessCounterSample> One(long privateBytes) =>
            new() { [denied] = new ProcessCounterSample(privateBytes, privateBytes, -1) };

        int fallbackCalls = 0;
        ResourceSnapshot recovered = ResourceTelemetry.Capture(plan, Reader, ids =>
        {
            fallbackCalls++;
            Require(ids.Count == 1 && ids.Contains(denied), "The fallback must receive only unreadable processes.");
            return One(50 * MiB);
        });
        Require(fallbackCalls == 1 && recovered.IsComplete && recovered.FallbackProcessCount == 1 &&
            recovered.AppPrivateBytes == 210 * MiB && recovered.HostPrivateBytes == 60 * MiB &&
            recovered.WebViewProcessCount == 2, "A recovered process was not counted exactly once.");

        foreach (Func<IReadOnlyCollection<int>, IReadOnlyDictionary<int, ProcessCounterSample>> failing in
                 new Func<IReadOnlyCollection<int>, IReadOnlyDictionary<int, ProcessCounterSample>>[]
                 {
                     _ => One(0),
                     _ => throw new InvalidOperationException("snapshot unavailable")
                 })
        {
            ResourceSnapshot partial = ResourceTelemetry.Capture(plan, Reader, failing);
            Require(!partial.IsComplete && partial.UnmeasuredProcessCount == 1 && partial.AppPrivateBytes == 160 * MiB &&
                partial.ProcessSamples.All(process => process.ProcessId != denied),
                "A missing sample was treated as a complete or zero value.");
        }

        ResourceSnapshot vanished = ResourceTelemetry.Capture(plan, Reader, _ => new Dictionary<int, ProcessCounterSample>());
        Require(vanished.IsComplete && vanished.AppPrivateBytes == 160 * MiB, "A process that exited counted as missing.");
        ProcessReadStatus AllReadable(int id, out ProcessCounterSample sample)
        {
            sample = new ProcessCounterSample(MiB, MiB, 1);
            return ProcessReadStatus.Ok;
        }
        _ = ResourceTelemetry.Capture(plan, AllReadable,
            _ => throw new NotSupportedException("The machine-wide snapshot ran although nothing was missing."));
        VerifyPressureWithMissingSamples();
        return Task.CompletedTask;
    }

    // Fixed thresholds, independent of this PC; the surrounding reset restores the pinned ones.
    private void VerifyPressureWithMissingSamples()
    {
        const long MiB = 1048576L;
        _memoryPressureEnterBytes = 3584 * MiB;
        _memoryPressureExitBytes = 3010 * MiB;
        _systemElevatedMemoryEnterBytes = 3221 * MiB;
        _systemElevatedMemoryExitBytes = 4509 * MiB;
        _systemLowMemoryEnterBytes = 1933 * MiB;
        _systemLowMemoryExitBytes = 2899 * MiB;

        // Free memory between the system exit line and the 35% app line: app bytes still matter.
        long total = (long)(_systemElevatedMemoryExitBytes / 0.30);
        long inBand = _systemElevatedMemoryExitBytes + 1;
        long comfortable = total / 2;
        long critical = _systemLowMemoryEnterBytes - 1;
        MemoryPressureLevel Evaluate(MemoryPressureLevel previous, long appBytes, long available, int missing) =>
            EvaluateMemoryPressure(previous, new ResourceSnapshot
            {
                AppPrivateBytes = appBytes, SystemTotalBytes = total,
                SystemAvailableBytes = available, UnmeasuredProcessCount = missing
            }, out _, out _, out _);

        long small = 100 * MiB;
        var checks = new (string Name, MemoryPressureLevel Actual, MemoryPressureLevel Expected)[]
        {
            ("complete sample recovers", Evaluate(MemoryPressureLevel.Elevated, small, inBand, 0), MemoryPressureLevel.Normal),
            ("missing sample holds the level", Evaluate(MemoryPressureLevel.Elevated, small, inBand, 2), MemoryPressureLevel.Elevated),
            ("missing sample cannot leave critical for normal", Evaluate(MemoryPressureLevel.Critical, small, inBand, 2), MemoryPressureLevel.Elevated),
            ("plenty of free RAM recovers anyway", Evaluate(MemoryPressureLevel.Elevated, small, comfortable, 2), MemoryPressureLevel.Normal),
            ("missing sample alone raises nothing", Evaluate(MemoryPressureLevel.Normal, small, inBand, 2), MemoryPressureLevel.Normal),
            ("lower bound can still raise", Evaluate(MemoryPressureLevel.Normal, _memoryPressureEnterBytes, inBand, 2), MemoryPressureLevel.Elevated),
            ("Windows low memory wins with no app data", Evaluate(MemoryPressureLevel.Normal, 0, critical, 4), MemoryPressureLevel.Critical)
        };
        foreach (var check in checks)
            Require(check.Actual == check.Expected, $"Pressure with missing samples: {check.Name} gave {check.Actual}.");
        Require(HasPressureSignal(new ResourceSnapshot { SystemAvailableBytes = 1 }) && !HasPressureSignal(new ResourceSnapshot()),
            "Windows free memory alone must be enough to evaluate pressure.");
    }

    // Uses a real process this account may not open, when the machine offers one.
    private void VerifyRealUnreadableProcess()
    {
        foreach (Process candidate in Process.GetProcesses())
        {
            using (candidate)
            {
                int id = candidate.Id;
                if (id <= 4 || ProcessCounters.Read(id, out _) != ProcessReadStatus.Unreadable)
                    continue;
                if (ProcessCounters.ReadFromSystemSnapshot(new[] { id }).TryGetValue(id, out ProcessCounterSample sample) &&
                    sample.PrivateBytes > 0)
                    return;
            }
        }
        throw new SelfTestSkipException("Every process on this machine could be opened; the real fallback was not exercised.");
    }

    private async Task VerifySuspendResumeSelfTest()
    {
        BrowserTabState[] tabs = await OpenSelfTestTabsAsync(2, load: true);
        BrowserTabState target = tabs[0];
        CoreWebView2 core = target.WebView.CoreWebView2;
        await WaitUntilAsync(() => !target.WebView.IsVisible, "the inactive tab to be hidden");
        // Suspension is best-effort in WebView2; a refusal is reported as not exercised.
        if (!await core.TrySuspendAsync())
        {
            Require(!core.IsSuspended && !target.Sleeping, "A refused suspend left an inconsistent state.");
            throw new SelfTestSkipException("WebView2 refused the best-effort suspend; resume was not exercised.");
        }
        Require(core.IsSuspended, "WebView2 reported success but is not suspended.");
        target.Sleeping = true; // As the saver marks it.
        await ActivateBrowserTabAsync(target);
        await WaitUntilAsync(() => !core.IsSuspended && !target.Sleeping, "the tab to resume when shown");
        await WaitForPageAsync(target);
    }

    private async Task VerifyHibernateRestoreSelfTest()
    {
        BrowserTabState[] tabs = await OpenSelfTestTabsAsync(2, load: true);
        BrowserTabState target = tabs[0];
        int id = target.Id;
        await HibernateBrowserTabAsync(target, "selftest");
        Require(target.Hibernated && !target.Initialized, "The tab was not hibernated.");
        await ActivateBrowserTabAsync(target);
        Require(target.Initialized && !target.Hibernated && target.Id == id, "The tab was not restored.");
        await WaitForPageAsync(target);
    }

    private async Task VerifyHibernateGuardsSelfTest()
    {
        BrowserTabState[] tabs = await OpenSelfTestTabsAsync(2, load: true);
        BrowserTabState target = tabs[0];
        target.Pinned = true;
        await HibernateBrowserTabAsync(target, "selftest-pinned");
        Require(target.Initialized && !target.Hibernated, "A pinned tab was hibernated.");
        target.Pinned = false;
        target.ActiveDownloadCount = 1;
        await HibernateBrowserTabAsync(target, "selftest-download");
        Require(target.Initialized && !target.Hibernated, "A tab with an active download was hibernated.");
        target.ActiveDownloadCount = 0;
        await HibernateBrowserTabAsync(tabs[1], "selftest-visible");
        Require(tabs[1].Initialized, "The visible tab was hibernated.");
    }

    private async Task VerifyCrashRecoverySelfTest()
    {
        BrowserTabState[] tabs = await OpenSelfTestTabsAsync(2, load: true);
        BrowserTabState target = tabs[0];
        int id = target.Id;
        object oldView = target.WebView;
        await RecreateBrowserTabAfterFailureAsync(target, "selftest");
        Require(target.Id == id && target.Initialized && !target.Hibernated && !ReferenceEquals(oldView, target.WebView),
            "The failed tab was not recreated.");
        await WaitForPageAsync(target);
    }

    private int SelfTestRendererCount() => ResourceTelemetry.CreateCapturePlan(_webEnvironment)
        .WebViewProcesses.Count(process => process.Kind == "Renderer");

    private async Task VerifyClosedTabsReleaseSelfTest()
    {
        await OpenSelfTestTabsAsync(4, load: true);
        int before = SelfTestRendererCount();
        Require(before > 0, "No renderer process for four loaded tabs.");
        DisposeSelfTestBrowser();
        await WaitUntilAsync(() => SelfTestRendererCount() < before, "renderer processes to exit after closing tabs", 25000);
        SelfTestNote($"renderers {before} -> {SelfTestRendererCount()}");
    }

    private async Task VerifyCpuBaselineSelfTest()
    {
        await OpenSelfTestTabsAsync(1, load: true);
        ResourceSnapshot sample = ResourceTelemetry.Capture(_webEnvironment);
        Require(sample.CapturedTimestamp > 0 && sample.ProcessSamples.Count > 0 &&
            sample.ProcessSamples.All(process => process.PrivateBytes >= 0), "WebView processes were not sampled.");
        _cpuBaselines[int.MaxValue] = new CpuProcessBaseline
        {
            TotalProcessorTimeTicks = TimeSpan.TicksPerSecond,
            Timestamp = sample.CapturedTimestamp
        };
        AnalyzeProcessCpu(new ResourceSnapshot
        {
            CapturedTimestamp = sample.CapturedTimestamp,
            ProcessSamples = Array.Empty<ResourceProcessSample>()
        });
        Require(_cpuBaselines.Count == 0, "CPU baselines of exited processes were kept.");
    }

    // ProcessCounters replaced System.Diagnostics.Process for routine sampling: same numbers.
    private async Task VerifyCounterEquivalenceSelfTest()
    {
        await OpenSelfTestTabsAsync(1, load: true);
        ResourceCapturePlan plan = ResourceTelemetry.CreateCapturePlan(_webEnvironment);
        Require(plan.WebViewProcesses.Count > 0, "No WebView processes to compare.");
        await Task.Run(() =>
        {
            long nativeTotal = 0, referenceTotal = 0;
            int compared = 0;
            foreach (int id in SelfTestProcessIds(plan))
            {
                if (!TryReadWithProcessClass(id, out ProcessCounterSample reference) ||
                    ProcessCounters.Read(id, out ProcessCounterSample native) != ProcessReadStatus.Ok)
                    continue; // A WebView process may exit while the test runs.
                compared++;
                nativeTotal += native.PrivateBytes;
                referenceTotal += reference.PrivateBytes;
                Require(native.PrivateBytes > 0 && native.WorkingSetBytes > 0, $"Empty counters for a live process ({id}).");
                // Read second, so CPU time can only have moved forward.
                Require(native.TotalProcessorTimeTicks >= reference.TotalProcessorTimeTicks &&
                    native.TotalProcessorTimeTicks - reference.TotalProcessorTimeTicks <= 5 * TimeSpan.TicksPerSecond,
                    $"CPU time disagrees with System.Diagnostics ({id}).");
            }
            Require(compared >= 2 && Math.Abs(nativeTotal - referenceTotal) <= Math.Max(64L * 1048576, referenceTotal / 10),
                $"Private bytes disagree: processes={compared}, native={nativeTotal}, reference={referenceTotal}.");

            Require(ProcessCounters.Read(int.MaxValue, out _) == ProcessReadStatus.Exited, "An impossible id must read as exited.");
            using Process exited = Process.Start(new ProcessStartInfo(
                Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c exit") { UseShellExecute = false, CreateNoWindow = true })
                ?? throw new SelfTestBlockedException("Probe process did not start.");
            // The Process object still holds a handle, so the id still resolves.
            Require(exited.WaitForExit(5000) && ProcessCounters.Read(exited.Id, out _) == ProcessReadStatus.Exited,
                "An exited process was not reported as exited.");
        });
    }

    // A guard against going back to machine-wide snapshots, not a benchmark: the margin is large.
    private async Task VerifyCounterCostSelfTest()
    {
        await OpenSelfTestTabsAsync(1, load: true);
        ResourceCapturePlan plan = ResourceTelemetry.CreateCapturePlan(_webEnvironment);
        await Task.Run(() =>
        {
            int[] ids = SelfTestProcessIds(plan);
            double nativeMs = MedianMilliseconds(15, () => { foreach (int id in ids) ProcessCounters.Read(id, out _); });
            double referenceMs = MedianMilliseconds(5, () => { foreach (int id in ids) TryReadWithProcessClass(id, out _); });
            Require(nativeMs * 5 <= referenceMs, $"Counter capture is not cheaper: {nativeMs:0.00} ms vs {referenceMs:0.00} ms.");
            SelfTestNote(FormattableString.Invariant($"processes={ids.Length}; captureMs={nativeMs:0.00}; processClassMs={referenceMs:0.00}"));
        });
    }

    private static int[] SelfTestProcessIds(ResourceCapturePlan plan) =>
        plan.WebViewProcesses.Select(process => process.ProcessId).Append(plan.HostProcessId).Distinct().ToArray();

    // The previous sampling method, kept here only as the reference.
    private static bool TryReadWithProcessClass(int id, out ProcessCounterSample sample)
    {
        try
        {
            using Process process = Process.GetProcessById(id);
            sample = new ProcessCounterSample(
                process.PrivateMemorySize64, process.WorkingSet64, process.TotalProcessorTime.Ticks);
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            sample = default;
            return false;
        }
    }

    private static double MedianMilliseconds(int runs, Action action)
    {
        var samples = new double[runs];
        for (int i = 0; i < runs; i++)
        {
            long start = Stopwatch.GetTimestamp();
            action();
            samples[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
        Array.Sort(samples);
        return samples[runs / 2];
    }

    private async Task VerifyIdleHeartbeatSelfTest()
    {
        int ticks = 0;
        using (var timer = new PausableTimer(() => Interlocked.Increment(ref ticks), TimeSpan.FromMilliseconds(20)))
        {
            Require(!timer.IsRunning && Volatile.Read(ref ticks) == 0, "A new timer must stay disarmed.");
            timer.SetRunning(true);
            await WaitUntilAsync(() => Volatile.Read(ref ticks) >= 3, "the timer to fire");
            timer.SetRunning(false);
            await Task.Delay(100); // Silence is what is being measured: let a queued tick finish.
            int paused = Volatile.Read(ref ticks);
            await Task.Delay(200);
            Require(Volatile.Read(ref ticks) == paused, "A paused timer kept firing.");
            timer.SetRunning(true);
            await WaitUntilAsync(() => Volatile.Read(ref ticks) >= paused + 2, "the timer to resume");
        }

        // Self-test normally runs without diagnostics, so wire them up just for this check.
        InitializePerformanceDiagnostics();
        try
        {
            await ExpectHeartbeatAsync(true, "window shown");
            Hide();
            await ExpectHeartbeatAsync(false, "hidden");
            Show();
            await ExpectHeartbeatAsync(true, "shown again");
            await ChangeWindowStateAsync(WindowState.Minimized);
            Require(_uiHeartbeatTimer?.IsRunning == false, "The UI heartbeat kept running in a minimised window.");
            await ChangeWindowStateAsync(WindowState.Normal);
            Require(_uiHeartbeatTimer?.IsRunning == true, "The UI heartbeat did not return with the window.");
        }
        finally { StopPerformanceDiagnostics(); }
    }

    private Task ExpectHeartbeatAsync(bool running, string moment) =>
        WaitUntilAsync(() => _uiHeartbeatTimer?.IsRunning == running,
            $"the UI heartbeat to be {(running ? "armed" : "disarmed")}: {moment}", 5000);
}
