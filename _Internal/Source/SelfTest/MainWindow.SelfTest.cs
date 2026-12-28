using System.Diagnostics;
using System.IO;
using System.Text;

namespace WorkChatMini;

internal enum SelfTestStatus { Pass, Fail, Skip, Blocked }

// The case does not apply on this run, for example WebView2 declined a best-effort request.
internal sealed class SelfTestSkipException : Exception
{
    internal SelfTestSkipException(string reason) : base(reason) { }
}

// A prerequisite is missing, so the behaviour could not be verified. A blocked case fails the run.
internal sealed class SelfTestBlockedException : Exception
{
    internal SelfTestBlockedException(string reason) : base(reason) { }
}

// In-app test harness. Case ids are "group.name"; see docs/TESTING.md.
public partial class MainWindow
{
    private sealed record SelfTestCase(string Id, bool Quick, Func<Task> Run, int TimeoutSeconds = 30);

    private sealed record SelfTestResult(
        string Id, SelfTestStatus Status, long ElapsedMs, string Details, string Evidence = "");

    private const string RetiredDataCaseId = "data.retired-features-untouched";
    private readonly List<string> _selfTestNotes = new();
    private SelfTestWebServer? _selfTestServer;
    private bool _selfTestCaseHung;
    private int _selfTestBrowserExits;

    private void SelfTestNote(string text) => _selfTestNotes.Add(text);

    private IEnumerable<SelfTestCase> RegisteredSelfTests() =>
        SmokeCases().Concat(CoreCases()).Concat(ResourceCases()).Concat(PerformanceCases())
            .Concat(UiCases()).Concat(DataCases()).Concat(SecurityCases()).Concat(LinkCases()).Concat(DownloadCases()).Concat(EndToEndCases());

    private async Task RunSelfTestAfterEnvironmentAsync()
    {
        string mode = AppRuntime.SelfTestMode;
        long startupMs = _startupStopwatch.ElapsedMilliseconds;
        var clock = Stopwatch.StartNew();
        var results = new List<SelfTestResult>();
        var metrics = new List<string>();
        Title = $"WorkChat Mini Self Test ({mode})";
        AppLogger.Info("SELFTEST", $"Starting | mode={mode} | startupMs={startupMs}");
        CrashDiagnostics.UpdateContext("SelfTest", string.Empty, $"selftest-{mode}-start");
        if (mode == "lifecycle")
        {
            await WaitForSessionEndMessagesAsync();
            return;
        }

        try
        {
            PinSelfTestMemoryPressure();
            _selfTestServer = new SelfTestWebServer();
            if (mode == "benchmark")
                results.Add(await RunSelfTestCaseAsync(
                    new SelfTestCase("benchmark.round", false, () => RunBenchmarkRoundAsync(metrics), 180)));
            else if (mode == "capture")
                results.Add(await RunSelfTestCaseAsync(
                    new SelfTestCase("capture.screens", false, CaptureScreensAsync, 150)));
            else
                await RunSelfTestSuiteAsync(mode == "quick", results);
        }
        catch (Exception ex)
        {
            AppLogger.Error("SELFTEST", "Harness failed", ex);
            results.Add(new SelfTestResult("harness.run", SelfTestStatus.Fail, 0, ex.Message, SelfTestEvidence(ex)));
        }
        finally
        {
            _selfTestServer?.Dispose();
        }

        int exitCode = WriteSelfTestReport(mode, results, startupMs, clock.Elapsed, metrics);
        _isExiting = true;
        _memorySaverTimer.Stop();
        _smartWakeHoverTimer.Stop();
        _responsiveZoomTimer?.Stop();
        DisposeSelfTestBrowser();
        System.Windows.Application.Current.Shutdown(exitCode);
    }

    // The app could not even start a WebView2 environment: report it instead of showing a dialog.
    private void ReportSelfTestStartupBlocked(Exception ex)
    {
        var results = new[]
        {
            new SelfTestResult("smoke.environment", SelfTestStatus.Blocked, 0,
                $"WebView2 environment unavailable: {ex.Message}", SelfTestEvidence(ex))
        };
        int exitCode = WriteSelfTestReport(AppRuntime.SelfTestMode, results,
            _startupStopwatch.ElapsedMilliseconds, TimeSpan.Zero, Array.Empty<string>());
        _isExiting = true;
        System.Windows.Application.Current.Shutdown(exitCode);
    }

    private async Task RunSelfTestSuiteAsync(bool quickOnly, List<SelfTestResult> results)
    {
        var all = RegisteredSelfTests().ToList();
        string[] duplicates = all.GroupBy(item => item.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToArray();
        if (duplicates.Length > 0)
            throw new InvalidOperationException($"Duplicate case ids: {string.Join(", ", duplicates)}");

        IReadOnlyList<string> wanted = AppRuntime.SelfTestCaseFilter;
        List<SelfTestCase> selected = wanted.Count > 0
            ? all.Where(item => wanted.Contains(item.Id, StringComparer.OrdinalIgnoreCase)).ToList()
            : all.Where(item => !quickOnly || item.Quick).ToList();
        foreach (string unknown in wanted.Where(id => id != RetiredDataCaseId &&
                     all.All(item => !string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase))))
            results.Add(new SelfTestResult(unknown, SelfTestStatus.Blocked, 0, "No such case id."));
        if (AppRuntime.SelfTestShuffleSeed is int seed)
        {
            var random = new Random(seed);
            selected = selected.OrderBy(_ => random.Next()).ToList();
        }

        // Data left by retired features is planted before any case and checked after all of them.
        IReadOnlyDictionary<string, byte[]> retired = SeedRetiredFeatureData();
        foreach (SelfTestCase item in selected)
        {
            results.Add(_selfTestCaseHung
                ? new SelfTestResult(item.Id, SelfTestStatus.Blocked, 0, "Not run: an earlier case hung.")
                : await RunSelfTestCaseAsync(item));
        }
        results.Add(await RunSelfTestCaseAsync(new SelfTestCase(RetiredDataCaseId, true,
            () => VerifyRetiredFeatureData(retired))));
    }

    private async Task<SelfTestResult> RunSelfTestCaseAsync(SelfTestCase item)
    {
        _selfTestNotes.Clear();
        int browserExits = _selfTestBrowserExits;
        var clock = Stopwatch.StartNew();
        SelfTestStatus status = SelfTestStatus.Pass;
        string reason = string.Empty, evidence = string.Empty;
        Task? running = null;
        try
        {
            await ResetSelfTestShellAsync();
            running = item.Run();
            await running.WaitAsync(TimeSpan.FromSeconds(item.TimeoutSeconds));
        }
        catch (SelfTestSkipException ex) { status = SelfTestStatus.Skip; reason = ex.Message; }
        catch (SelfTestBlockedException ex) { status = SelfTestStatus.Blocked; reason = ex.Message; }
        catch (TimeoutException ex) when (running is { IsCompleted: false })
        {
            _selfTestCaseHung = true;
            status = SelfTestStatus.Fail;
            reason = $"Timed out after {item.TimeoutSeconds} s.";
            evidence = SelfTestEvidence(ex);
        }
        catch (Exception ex)
        {
            status = SelfTestStatus.Fail;
            reason = ex.Message;
            evidence = SelfTestEvidence(ex);
            AppLogger.Error("SELFTEST", $"FAIL | {item.Id}", ex);
        }

        if (!_selfTestCaseHung)
        {
            try { await ResetSelfTestShellAsync(); }
            catch (Exception ex)
            {
                status = SelfTestStatus.Fail;
                reason = $"{reason} Cleanup failed: {ex.Message}".Trim();
                evidence = SelfTestEvidence(ex);
            }
        }
        if (_selfTestBrowserExits > browserExits)
        {
            status = SelfTestStatus.Fail;
            reason = $"{reason} The WebView2 browser process ended unexpectedly.".Trim();
        }
        string details = string.Join("; ", _selfTestNotes.Prepend(reason).Where(text => text.Length > 0));
        AppLogger.Info("SELFTEST", $"{status} | {item.Id} | {clock.ElapsedMilliseconds}ms | {details}");
        return new SelfTestResult(item.Id, status, clock.ElapsedMilliseconds, details.ReplaceLineEndings(" "), evidence);
    }

    private static string SelfTestEvidence(Exception ex) => string.Join(Environment.NewLine,
        (ex.StackTrace ?? string.Empty).Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Contains("WorkChatMini", StringComparison.Ordinal))
            .Take(4)
            .Prepend(ex.GetType().Name));

    // Returns the process exit code: 0 passed, 1 failed, 2 only blocked.
    private int WriteSelfTestReport(string mode, IReadOnlyList<SelfTestResult> results, long startupMs,
        TimeSpan duration, IReadOnlyList<string> metrics)
    {
        int Count(SelfTestStatus status) => results.Count(item => item.Status == status);
        int passed = Count(SelfTestStatus.Pass), failed = Count(SelfTestStatus.Fail);
        int skipped = Count(SelfTestStatus.Skip), blocked = Count(SelfTestStatus.Blocked);

        var report = new StringBuilder();
        report.AppendLine($"WorkChat Mini {AppRuntime.BuildText} Self Test");
        report.AppendLine($"Mode: {mode}");
        report.AppendLine($"Time: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        report.AppendLine(AppRuntime.SelfTestShuffleSeed is int seed ? $"Order: shuffled, seed {seed}" : "Order: registered");
        report.AppendLine();
        foreach (SelfTestResult item in results)
        {
            report.AppendLine($"{item.Status.ToString().ToUpperInvariant(),-7} {item.Id,-40} {item.ElapsedMs,6} ms  {item.Details}".TrimEnd());
            if (item.Status != SelfTestStatus.Pass && item.Evidence.Length > 0)
                foreach (string line in item.Evidence.Split(Environment.NewLine))
                    report.AppendLine($"    | {line}");
        }
        report.AppendLine();
        foreach (string metric in metrics)
            report.AppendLine(metric);
        // "WARN" keeps older installed test runners strict: a blocked case is not a pass.
        report.AppendLine($"Result: {passed} PASS / {failed} FAIL / {blocked} WARN");
        report.AppendLine($"Skipped: {skipped}");
        report.AppendLine($"Cases: {results.Count}");
        report.AppendLine($"Duration: {duration.TotalSeconds:0} s");
        report.AppendLine($"Startup: {startupMs} ms");
        report.AppendLine($"Logs: {AppLogger.LogsDirectory}");

        Directory.CreateDirectory(AppRuntime.DataDirectory);
        File.WriteAllText(Path.Combine(AppRuntime.DataDirectory, "SELFTEST-REPORT.txt"), report.ToString(), Encoding.UTF8);
        AppLogger.Info("SELFTEST", $"Finished | pass={passed} | fail={failed} | skip={skipped} | blocked={blocked}");
        return failed > 0 ? 1 : blocked > 0 ? 2 : 0;
    }
}
