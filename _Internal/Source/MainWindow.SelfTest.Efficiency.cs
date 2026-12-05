using System.Diagnostics;
using System.Windows;
using System.Windows.Input;

namespace WorkChatMini;

public partial class MainWindow
{
    private string _unreadableProcessDetails = string.Empty;

    // A process that is alive but unreadable must never lower the totals or the pressure level.
    private async Task VerifyUnmeasuredProcessSelfTest()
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
            if (ids.Count != 1 || !ids.Contains(denied))
                throw new InvalidOperationException("The fallback must receive only unreadable processes.");
            return One(50 * MiB);
        });
        if (fallbackCalls != 1 || !recovered.IsComplete || recovered.FallbackProcessCount != 1 ||
            recovered.AppPrivateBytes != 210 * MiB || recovered.HostPrivateBytes != 60 * MiB ||
            recovered.WebViewProcessCount != 2)
            throw new InvalidOperationException("A recovered process was not counted exactly once.");

        foreach (Func<IReadOnlyCollection<int>, IReadOnlyDictionary<int, ProcessCounterSample>> failing in
                 new Func<IReadOnlyCollection<int>, IReadOnlyDictionary<int, ProcessCounterSample>>[]
                 {
                     _ => One(0),
                     _ => throw new InvalidOperationException("snapshot unavailable")
                 })
        {
            ResourceSnapshot partial = ResourceTelemetry.Capture(plan, Reader, failing);
            if (partial.IsComplete || partial.UnmeasuredProcessCount != 1 || partial.AppPrivateBytes != 160 * MiB ||
                partial.ProcessSamples.Any(process => process.ProcessId == denied))
                throw new InvalidOperationException("A missing sample was treated as a complete or zero value.");
        }

        ResourceSnapshot vanished = ResourceTelemetry.Capture(plan, Reader,
            _ => new Dictionary<int, ProcessCounterSample>());
        if (!vanished.IsComplete || vanished.AppPrivateBytes != 160 * MiB)
            throw new InvalidOperationException("A process that exited before the fallback counted as missing.");

        ProcessReadStatus AllReadable(int id, out ProcessCounterSample sample)
        {
            sample = new ProcessCounterSample(MiB, MiB, 1);
            return ProcessReadStatus.Ok;
        }
        _ = ResourceTelemetry.Capture(plan, AllReadable,
            _ => throw new NotSupportedException("The machine-wide snapshot ran although nothing was missing."));

        VerifyPressureWithMissingSamples();
        await Task.Run(VerifyRealUnreadableProcess);
    }

    private void VerifyPressureWithMissingSamples()
    {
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

        long small = 100 * 1048576L;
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
        {
            if (check.Actual != check.Expected)
                throw new InvalidOperationException($"Pressure with missing samples: {check.Name} gave {check.Actual}.");
        }
        if (!HasPressureSignal(new ResourceSnapshot { SystemAvailableBytes = 1 }) || HasPressureSignal(new ResourceSnapshot()))
            throw new InvalidOperationException("Windows free memory alone must be enough to evaluate pressure.");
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
                if (!ProcessCounters.ReadFromSystemSnapshot(new[] { id }).TryGetValue(id, out ProcessCounterSample sample))
                    continue; // It exited in between.
                if (sample.PrivateBytes <= 0)
                    continue; // Pseudo processes report no private bytes.
                _unreadableProcessDetails = "real unreadable process recovered from system snapshot";
                return;
            }
        }
        _unreadableProcessDetails = "no unreadable process available; real fallback not exercised";
    }

    // Hover and press must not create a WebView unless Fast app switching is on.
    private Task VerifyHoverPrewarmSelfTest()
    {
        MiniSite[] sites = { MiniSite.Messenger, MiniSite.Facebook, MiniSite.YouTube, MiniSite.Discord, MiniSite.Zalo };
        bool originalSetting = _settings.FastAppSwitchingEnabled;
        MemoryPressureLevel originalPressure = _memoryPressureLevel;
        if (new AppSettings().FastAppSwitchingEnabled)
            throw new InvalidOperationException("Fast app switching must be off by default.");

        void Raise(UIElement element, RoutedEvent routed) =>
            element.RaiseEvent(new System.Windows.Input.MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = routed });
        void Press(UIElement element) => element.RaiseEvent(
            new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
            { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent });
        void ExpectUntouched(MiniSite site, string moment)
        {
            if (_intentPrewarmSites.Count != 0 || _siteInitializationTasks.Count != 0 || IsSiteInitialized(site))
                throw new InvalidOperationException($"{moment} created an app: {site}.");
        }

        AttachSmartWakeHoverHandlers();
        try
        {
            _memoryPressureLevel = MemoryPressureLevel.Normal;
            _settings.FastAppSwitchingEnabled = false;
            foreach (MiniSite site in sites)
            {
                foreach (UIElement target in new UIElement[] { GetSiteButton(site), GetSiteMenuItem(site) })
                {
                    Raise(target, Mouse.MouseEnterEvent);
                    if (_smartWakeHoverTimer.IsEnabled)
                        throw new InvalidOperationException($"Hover scheduled app creation: {site}.");
                    Press(target);
                    ExpectUntouched(site, "Hover or press");
                    Raise(target, Mouse.MouseLeaveEvent);
                }
            }

            _hibernatedSites.Add(MiniSite.Facebook);
            try
            {
                Raise(GetSiteButton(MiniSite.Facebook), Mouse.MouseEnterEvent);
                Press(GetSiteButton(MiniSite.Facebook));
                if (_smartWakeHoverTimer.IsEnabled)
                    throw new InvalidOperationException("Hover scheduled restoring a hibernated app.");
                ExpectUntouched(MiniSite.Facebook, "Hovering a hibernated app");
            }
            finally { _hibernatedSites.Remove(MiniSite.Facebook); }

            // Smart Wake for an app that already exists and sleeps is unchanged.
            _sleepingSites.Add(MiniSite.Zalo);
            try
            {
                Raise(GetSiteButton(MiniSite.Zalo), Mouse.MouseEnterEvent);
                if (!_smartWakeHoverTimer.IsEnabled || _smartWakeHoverTimer.Interval != SmartWakeHoverDelay)
                    throw new InvalidOperationException("Smart Wake no longer resumes a sleeping app on hover.");
                Raise(GetSiteButton(MiniSite.Zalo), Mouse.MouseLeaveEvent);
            }
            finally { _sleepingSites.Remove(MiniSite.Zalo); }

            // Opted in: hover arms the creation timer, leaving cancels it, memory pressure blocks it.
            _settings.FastAppSwitchingEnabled = true;
            Raise(GetSiteButton(MiniSite.YouTube), Mouse.MouseEnterEvent);
            if (!_smartWakeHoverTimer.IsEnabled || _smartWakeHoverSite != MiniSite.YouTube ||
                _smartWakeHoverTimer.Interval != IntentPrewarmHoverDelay)
                throw new InvalidOperationException("Fast app switching did not schedule a prewarm.");
            Raise(GetSiteButton(MiniSite.YouTube), Mouse.MouseLeaveEvent);
            _memoryPressureLevel = MemoryPressureLevel.Elevated;
            Raise(GetSiteButton(MiniSite.YouTube), Mouse.MouseEnterEvent);
            Press(GetSiteButton(MiniSite.YouTube));
            if (_smartWakeHoverTimer.IsEnabled)
                throw new InvalidOperationException("Fast app switching ignored memory pressure.");
            ExpectUntouched(MiniSite.YouTube, "Prewarm under memory pressure");

            ShowSettingsPage("playback");
            var toggle = _settingsFlyoutRows?.Children.OfType<System.Windows.Controls.Primitives.ToggleButton>()
                .SingleOrDefault(item => item.Content as string == "Fast app switching");
            if (toggle?.IsChecked != true)
                throw new InvalidOperationException("Settings does not show the real Fast app switching state.");
            ShowSettingsPage("root");
        }
        finally
        {
            _smartWakeHoverTimer.Stop();
            _smartWakeHoverSite = null;
            _settings.FastAppSwitchingEnabled = originalSetting;
            _memoryPressureLevel = originalPressure;
        }
        return Task.CompletedTask;
    }
}
