using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace WorkChatMini;

public partial class MainWindow
{
    private string _processCounterDetails = string.Empty;

    // ProcessCounters replaced System.Diagnostics.Process for routine sampling: the numbers must
    // stay the same and a capture must stay cheap on the same set of processes.
    private async Task VerifyProcessCountersSelfTest()
    {
        ResourceCapturePlan plan = ResourceTelemetry.CreateCapturePlan(_webEnvironment);
        if (plan.WebViewProcesses.Count == 0)
            throw new InvalidOperationException("No WebView processes to compare.");

        await Task.Run(() =>
        {
            int[] ids = plan.WebViewProcesses.Select(p => p.ProcessId).Append(plan.HostProcessId).Distinct().ToArray();
            long nativeTotal = 0, referenceTotal = 0;
            int compared = 0;
            foreach (int id in ids)
            {
                if (!TryReadWithProcessClass(id, out ProcessCounterSample reference) ||
                    ProcessCounters.Read(id, out ProcessCounterSample native) != ProcessReadStatus.Ok)
                    continue; // A WebView process may exit while the test runs.
                compared++;
                nativeTotal += native.PrivateBytes;
                referenceTotal += reference.PrivateBytes;
                if (native.PrivateBytes <= 0 || native.WorkingSetBytes <= 0)
                    throw new InvalidOperationException($"Empty counters for a live process ({id}).");
                // Read second, so CPU time can only have moved forward.
                if (native.TotalProcessorTimeTicks < reference.TotalProcessorTimeTicks ||
                    native.TotalProcessorTimeTicks - reference.TotalProcessorTimeTicks > 5 * TimeSpan.TicksPerSecond)
                    throw new InvalidOperationException($"CPU time disagrees with System.Diagnostics ({id}).");
            }
            if (compared < 2 || Math.Abs(nativeTotal - referenceTotal) > Math.Max(64L * 1048576, referenceTotal / 10))
                throw new InvalidOperationException(
                    $"Private bytes disagree: processes={compared}, native={nativeTotal}, reference={referenceTotal}.");

            double nativeMs = MedianMilliseconds(15, () => { foreach (int id in ids) ProcessCounters.Read(id, out _); });
            double referenceMs = MedianMilliseconds(5, () => { foreach (int id in ids) TryReadWithProcessClass(id, out _); });
            if (nativeMs * 5 > referenceMs)
                throw new InvalidOperationException($"Counter capture is not cheaper: {nativeMs:0.00} ms vs {referenceMs:0.00} ms.");
            _processCounterDetails = FormattableString.Invariant(
                $"processes={ids.Length}; captureMedianMs={nativeMs:0.00}; processClassMedianMs={referenceMs:0.00}");

            if (ProcessCounters.Read(int.MaxValue, out _) != ProcessReadStatus.Exited)
                throw new InvalidOperationException("A process id that cannot exist must read as exited.");
            using Process exited = Process.Start(new ProcessStartInfo(
                Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c exit") { UseShellExecute = false, CreateNoWindow = true })
                ?? throw new InvalidOperationException("Probe process did not start.");
            exited.WaitForExit(5000);
            // The Process object still holds a handle, so the id still resolves.
            if (!exited.HasExited || ProcessCounters.Read(exited.Id, out _) != ProcessReadStatus.Exited)
                throw new InvalidOperationException("An exited process was not reported as exited.");
        });
    }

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
            await Task.Delay(100);
            if (timer.IsRunning || Volatile.Read(ref ticks) != 0)
                throw new InvalidOperationException("A new timer must stay disarmed.");
            timer.SetRunning(true);
            await WaitForTicksAsync(() => Volatile.Read(ref ticks), 3);
            timer.SetRunning(false);
            await Task.Delay(100); // Let a tick that was already queued finish.
            int paused = Volatile.Read(ref ticks);
            await Task.Delay(200);
            if (Volatile.Read(ref ticks) != paused)
                throw new InvalidOperationException("A paused timer kept firing.");
            timer.SetRunning(true);
            await WaitForTicksAsync(() => Volatile.Read(ref ticks), paused + 2);
        }

        // Self-test normally runs without diagnostics, so wire them up just for this check.
        InitializePerformanceDiagnostics();
        try
        {
            await ExpectHeartbeatAsync(true, "window shown");
            WindowState = WindowState.Minimized;
            await ExpectHeartbeatAsync(false, "minimised");
            WindowState = WindowState.Normal;
            await ExpectHeartbeatAsync(true, "restored");
            Hide();
            await ExpectHeartbeatAsync(false, "hidden");
            Show();
            await ExpectHeartbeatAsync(true, "shown again");
        }
        finally
        {
            StopPerformanceDiagnostics();
            WindowState = WindowState.Normal;
            Show();
        }
    }

    private async Task ExpectHeartbeatAsync(bool running, string moment)
    {
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        if (_uiHeartbeatTimer?.IsRunning != running)
            throw new InvalidOperationException($"UI heartbeat should be {(running ? "armed" : "disarmed")}: {moment}.");
    }

    private static async Task WaitForTicksAsync(Func<int> read, int atLeast)
    {
        long start = Stopwatch.GetTimestamp();
        while (read() < atLeast)
        {
            if (Stopwatch.GetElapsedTime(start) > TimeSpan.FromSeconds(5))
                throw new InvalidOperationException("The timer did not fire.");
            await Task.Delay(20);
        }
    }
}
