using Microsoft.Web.WebView2.Core;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WorkChatMini;

internal sealed class ResourceSnapshot
{
    public long CapturedTimestamp { get; init; }
    public long AppPrivateBytes { get; init; }
    public long AppWorkingSetBytes { get; init; }
    public long HostPrivateBytes { get; init; }
    public long HostWorkingSetBytes { get; init; }
    public long HostProcessorTimeTicks { get; init; }
    public long SystemTotalBytes { get; init; }
    public long SystemAvailableBytes { get; init; }
    public int WebViewProcessCount { get; init; }
    // Live processes that could not be measured. When above zero every App* total is a lower bound.
    public int UnmeasuredProcessCount { get; init; }
    // Processes whose counters came from the machine-wide snapshot instead of their own handle.
    public int FallbackProcessCount { get; init; }
    public bool HostMeasured { get; init; } = true;
    public bool IsComplete => UnmeasuredProcessCount == 0;
    public IReadOnlyDictionary<string, long> WebViewPrivateBytesByKind { get; init; } = new Dictionary<string, long>();
    public IReadOnlyList<ResourceProcessSample> ProcessSamples { get; init; } = Array.Empty<ResourceProcessSample>();

    public double AppPrivateMiB => AppPrivateBytes / 1024.0 / 1024.0;
    public double AppWorkingSetMiB => AppWorkingSetBytes / 1024.0 / 1024.0;
    public double SystemAvailableGiB => SystemAvailableBytes / 1024.0 / 1024.0 / 1024.0;
    public double SystemAvailablePercent => SystemTotalBytes <= 0 ? 0 : 100.0 * SystemAvailableBytes / SystemTotalBytes;

    public string ProcessBreakdownText()
    {
        if (WebViewPrivateBytesByKind.Count == 0)
            return "none";

        return string.Join(", ", WebViewPrivateBytesByKind
            .OrderByDescending(pair => pair.Value)
            .Select(pair => $"{pair.Key}:{pair.Value / 1024.0 / 1024.0:0}MiB"));
    }
}

internal sealed record ResourceProcessDescriptor(int ProcessId, string Kind);
internal sealed record ResourceProcessSample(
    int ProcessId, string Kind, long PrivateBytes, long TotalProcessorTimeTicks, long WorkingSetBytes);

internal sealed class ResourceCapturePlan
{
    public IReadOnlyList<ResourceProcessDescriptor> WebViewProcesses { get; init; } = Array.Empty<ResourceProcessDescriptor>();
    public int HostProcessId { get; init; }
}

internal static class ResourceTelemetry
{
    private const string HostKind = "Host";

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    // WebView2 process enumeration belongs on the WebView/UI thread. Keep that step tiny and
    // read the per-process counters on a worker thread.
    public static ResourceCapturePlan CreateCapturePlan(CoreWebView2Environment? environment)
    {
        var descriptors = new List<ResourceProcessDescriptor>();
        var seen = new HashSet<int>();

        if (environment is not null)
        {
            try
            {
                foreach (CoreWebView2ProcessInfo info in environment.GetProcessInfos())
                {
                    if (!seen.Add(info.ProcessId))
                        continue;
                    descriptors.Add(new ResourceProcessDescriptor(info.ProcessId, info.Kind.ToString()));
                }
            }
            catch
            {
                // Environment shutdown/race. Host process is still measured by Capture(plan).
            }
        }

        return new ResourceCapturePlan
        {
            WebViewProcesses = descriptors,
            HostProcessId = Environment.ProcessId
        };
    }

    public static ResourceSnapshot Capture(ResourceCapturePlan plan) =>
        Capture(plan, ProcessCounters.Read, ProcessCounters.ReadFromSystemSnapshot);

    // Readers are parameters so the self-test can exercise missing and exited processes.
    internal static ResourceSnapshot Capture(
        ResourceCapturePlan plan,
        ProcessReader read,
        Func<IReadOnlyCollection<int>, IReadOnlyDictionary<int, ProcessCounterSample>> fallback)
    {
        var targets = new List<ResourceProcessDescriptor>(plan.WebViewProcesses.Count + 1);
        var seen = new HashSet<int>();
        foreach (ResourceProcessDescriptor descriptor in plan.WebViewProcesses)
        {
            if (descriptor.ProcessId != plan.HostProcessId && seen.Add(descriptor.ProcessId))
                targets.Add(descriptor);
        }
        targets.Add(new ResourceProcessDescriptor(plan.HostProcessId, HostKind));

        var measured = new Dictionary<int, ProcessCounterSample>(targets.Count);
        List<int>? unreadable = null;
        foreach (ResourceProcessDescriptor target in targets)
        {
            // A WebView2 process can exit between enumeration and this read; it then uses nothing.
            switch (read(target.ProcessId, out ProcessCounterSample counters))
            {
                case ProcessReadStatus.Ok:
                    measured[target.ProcessId] = counters;
                    break;
                case ProcessReadStatus.Unreadable:
                    (unreadable ??= new List<int>()).Add(target.ProcessId);
                    break;
            }
        }

        int fallbackCount = 0;
        int unmeasured = 0;
        if (unreadable is not null)
        {
            IReadOnlyDictionary<int, ProcessCounterSample>? recovered = null;
            try { recovered = fallback(unreadable); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
            {
                // Counted as unmeasured below.
            }

            foreach (int id in unreadable)
            {
                if (recovered is null)
                    unmeasured++;
                else if (!recovered.TryGetValue(id, out ProcessCounterSample counters))
                    continue; // Gone by the time of the snapshot.
                else if (counters.PrivateBytes <= 0)
                    unmeasured++;
                else
                {
                    measured[id] = counters;
                    fallbackCount++;
                }
            }
        }

        long appPrivate = 0;
        long appWorkingSet = 0;
        ProcessCounterSample host = new(0, 0, -1);
        bool hostMeasured = false;
        var byKind = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var processSamples = new List<ResourceProcessSample>(targets.Count);
        foreach (ResourceProcessDescriptor target in targets)
        {
            if (!measured.TryGetValue(target.ProcessId, out ProcessCounterSample counters))
                continue;

            appPrivate += counters.PrivateBytes;
            appWorkingSet += counters.WorkingSetBytes;
            if (target.ProcessId == plan.HostProcessId)
            {
                host = counters;
                hostMeasured = true;
                continue;
            }

            byKind[target.Kind] = byKind.TryGetValue(target.Kind, out long existing)
                ? existing + counters.PrivateBytes : counters.PrivateBytes;
            processSamples.Add(new ResourceProcessSample(
                target.ProcessId,
                target.Kind,
                counters.PrivateBytes,
                counters.TotalProcessorTimeTicks,
                counters.WorkingSetBytes));
        }

        (long total, long available) = GetPhysicalMemory();
        return new ResourceSnapshot
        {
            CapturedTimestamp = Stopwatch.GetTimestamp(),
            AppPrivateBytes = appPrivate,
            AppWorkingSetBytes = appWorkingSet,
            HostPrivateBytes = host.PrivateBytes,
            HostWorkingSetBytes = host.WorkingSetBytes,
            HostProcessorTimeTicks = host.TotalProcessorTimeTicks,
            HostMeasured = hostMeasured,
            SystemTotalBytes = total,
            SystemAvailableBytes = available,
            WebViewProcessCount = processSamples.Count,
            UnmeasuredProcessCount = unmeasured,
            FallbackProcessCount = fallbackCount,
            WebViewPrivateBytesByKind = byKind,
            ProcessSamples = processSamples
        };
    }

    // Rare crash-report paths can still use a synchronous snapshot. Routine resource sweeps use
    // CreateCapturePlan + Task.Run(Capture) so process inspection never sits on the WPF input path.
    public static ResourceSnapshot Capture(CoreWebView2Environment? environment) => Capture(CreateCapturePlan(environment));

    public static (long TotalBytes, long AvailableBytes) GetPhysicalMemory()
    {
        try
        {
            var status = new MEMORYSTATUSEX
            {
                dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>()
            };

            if (GlobalMemoryStatusEx(ref status))
            {
                long total = status.ullTotalPhys > (ulong)long.MaxValue ? long.MaxValue : (long)status.ullTotalPhys;
                long available = status.ullAvailPhys > (ulong)long.MaxValue ? long.MaxValue : (long)status.ullAvailPhys;
                return (Math.Max(0, total), Math.Max(0, available));
            }
        }
        catch
        {
            // Fall back to unknown values.
        }

        return (0, 0);
    }
}
