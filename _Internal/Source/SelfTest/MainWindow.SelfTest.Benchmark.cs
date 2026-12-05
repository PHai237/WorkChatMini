using System.Diagnostics;
using System.Globalization;
using System.Windows.Threading;

namespace WorkChatMini;

// One benchmark round with a fixed offline workload. The runner starts several rounds and
// aggregates the samples; nothing here passes or fails on a timing.
public partial class MainWindow
{
    private async Task RunBenchmarkRoundAsync(List<string> metrics)
    {
        void Report(string name, string unit, IEnumerable<double> samples) => metrics.Add(
            $"METRIC {name} {unit} {string.Join(";", samples.Select(value => value.ToString("0.###", CultureInfo.InvariantCulture)))}");
        async Task<double> TimeAsync(Func<Task> action)
        {
            long start = Stopwatch.GetTimestamp();
            await action();
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        Report("startup", "ms", new[] { (double)_startupStopwatch.ElapsedMilliseconds });

        // Warm-up: every tab loaded and visited once before anything is timed.
        BrowserTabState[] tabs = await OpenSelfTestTabsAsync(4, load: true);
        foreach (BrowserTabState tab in tabs)
            await ActivateBrowserTabAsync(tab);

        var switching = new List<double>();
        for (int i = 0; i < 40; i++)
        {
            BrowserTabState target = tabs[i % tabs.Length];
            switching.Add(await TimeAsync(() => ActivateBrowserTabAsync(target)));
        }
        Report("tab-switch", "ms", switching);

        var restoring = new List<double>();
        for (int i = 0; i < 8; i++)
        {
            BrowserTabState target = tabs[i % tabs.Length];
            await ActivateBrowserTabAsync(tabs[(i + 1) % tabs.Length]);
            await HibernateBrowserTabAsync(target, "benchmark");
            restoring.Add(await TimeAsync(async () =>
            {
                await ActivateBrowserTabAsync(target);
                await WaitForPageAsync(target);
            }));
        }
        Report("hibernated-tab-restore", "ms", restoring);

        var settings = new List<double>();
        EnsureSettingsFlyout();
        for (int round = 0; round < 3; round++)
        {
            foreach (string page in SettingsPages)
                settings.Add(await TimeAsync(() => { ShowSettingsPage(page); UpdateLayout(); return Task.CompletedTask; }));
        }
        ShowSettingsPage("root");
        Report("settings-page-render", "ms", settings);

        var capture = new List<double>();
        for (int i = 0; i < 30; i++)
        {
            ResourceCapturePlan plan = ResourceTelemetry.CreateCapturePlan(_webEnvironment);
            capture.Add(await Task.Run(() =>
            {
                long start = Stopwatch.GetTimestamp();
                _ = ResourceTelemetry.Capture(plan);
                return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }));
        }
        Report("resource-capture", "ms", capture);

        // Fixed observation windows: these delays are the measurement, not a wait for readiness.
        await Task.Delay(TimeSpan.FromSeconds(5));
        await ReportIdleAsync("visible-idle", Report);
        Hide();
        await Task.Delay(TimeSpan.FromSeconds(3));
        await ReportIdleAsync("hidden-idle", Report);
        Show();
    }

    private async Task ReportIdleAsync(string name, Action<string, string, IEnumerable<double>> report)
    {
        ResourceSnapshot before = await CaptureResourceSnapshotOffUiAsync();
        long start = Stopwatch.GetTimestamp();
        await Task.Delay(TimeSpan.FromSeconds(10));
        ResourceSnapshot after = await CaptureResourceSnapshotOffUiAsync();
        double wallTicks = Stopwatch.GetElapsedTime(start).Ticks;
        if (!before.IsComplete || !after.IsComplete)
            throw new SelfTestBlockedException("Some processes could not be measured.");
        var earlier = before.ProcessSamples.ToDictionary(process => process.ProcessId, process => process.TotalProcessorTimeTicks);
        long webViewTicks = after.ProcessSamples
            .Where(process => process.TotalProcessorTimeTicks >= 0 && earlier.ContainsKey(process.ProcessId))
            .Sum(process => Math.Max(0, process.TotalProcessorTimeTicks - earlier[process.ProcessId]));
        report($"{name}-host-cpu", "core%", new[] { (after.HostProcessorTimeTicks - before.HostProcessorTimeTicks) * 100.0 / wallTicks });
        report($"{name}-webview-cpu", "core%", new[] { webViewTicks * 100.0 / wallTicks });
        report($"{name}-host-private", "MiB", new[] { after.HostPrivateBytes / 1048576.0 });
        report($"{name}-app-private", "MiB", new[] { after.AppPrivateBytes / 1048576.0 });
        report($"{name}-webview-processes", "count", new[] { (double)after.WebViewProcessCount });
    }
}
