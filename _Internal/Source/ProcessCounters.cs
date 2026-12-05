using Microsoft.Win32.SafeHandles;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WorkChatMini;

// TotalProcessorTimeTicks is -1 when the CPU time could not be read.
internal readonly record struct ProcessCounterSample(
    long PrivateBytes, long WorkingSetBytes, long TotalProcessorTimeTicks);

// Exited processes no longer use memory. Unreadable ones still do and must never count as zero.
internal enum ProcessReadStatus { Ok, Exited, Unreadable }

internal delegate ProcessReadStatus ProcessReader(int processId, out ProcessCounterSample sample);

// Reads one process' memory and CPU counters through its own handle. System.Diagnostics.Process
// takes a snapshot of every process and thread on the machine for each PrivateMemorySize64 /
// WorkingSet64 lookup, which made a routine resource sweep far more expensive than the numbers it read.
internal static class ProcessCounters
{
    private const uint QueryLimitedInformation = 0x1000;
    private const uint StillActive = 259;
    private const int ErrorInvalidParameter = 87; // OpenProcess: no process has this id.

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryCountersEx
    {
        public uint Size;
        public uint PageFaultCount;
        public nuint PeakWorkingSetSize;
        public nuint WorkingSetSize;
        public nuint QuotaPeakPagedPoolUsage;
        public nuint QuotaPagedPoolUsage;
        public nuint QuotaPeakNonPagedPoolUsage;
        public nuint QuotaNonPagedPoolUsage;
        public nuint PagefileUsage;
        public nuint PeakPagefileUsage;
        public nuint PrivateUsage;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int processId);

    [DllImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessMemoryInfo(SafeProcessHandle process, ref MemoryCountersEx counters, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessTimes(SafeProcessHandle process, out long creation, out long exit,
        out long kernel, out long user);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetExitCodeProcess(SafeProcessHandle process, out uint exitCode);

    // The sample is meaningful only for Ok. Safe on any thread.
    internal static ProcessReadStatus Read(int processId, out ProcessCounterSample sample)
    {
        sample = default;
        using SafeProcessHandle process = OpenProcess(QueryLimitedInformation, false, processId);
        if (process.IsInvalid)
        {
            return Marshal.GetLastWin32Error() == ErrorInvalidParameter
                ? ProcessReadStatus.Exited
                : ProcessReadStatus.Unreadable;
        }

        // A handle can outlive its process; an exited one must not be reported as a live zero.
        if (!GetExitCodeProcess(process, out uint exitCode))
            return ProcessReadStatus.Unreadable;
        if (exitCode != StillActive)
            return ProcessReadStatus.Exited;

        var memory = new MemoryCountersEx { Size = (uint)Marshal.SizeOf<MemoryCountersEx>() };
        if (!GetProcessMemoryInfo(process, ref memory, memory.Size) ||
            !GetProcessTimes(process, out _, out _, out long kernel, out long user))
            return ProcessReadStatus.Unreadable;

        sample = new ProcessCounterSample(
            (long)memory.PrivateUsage, (long)memory.WorkingSetSize, Math.Max(0, kernel + user));
        return ProcessReadStatus.Ok;
    }

    // Fallback for live processes the handle path could not read. One machine-wide snapshot covers
    // all of them and needs no access to the process, so it is paid only when something is missing.
    // An id absent from the result is no longer running.
    internal static IReadOnlyDictionary<int, ProcessCounterSample> ReadFromSystemSnapshot(IReadOnlyCollection<int> processIds)
    {
        var wanted = new HashSet<int>(processIds);
        var found = new Dictionary<int, ProcessCounterSample>();
        foreach (Process process in Process.GetProcesses())
        {
            using (process)
            {
                if (!wanted.Contains(process.Id))
                    continue;
                long cpu;
                try { cpu = process.TotalProcessorTime.Ticks; }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    cpu = -1; // CPU time needs process access; memory comes from the snapshot.
                }
                found[process.Id] = new ProcessCounterSample(process.PrivateMemorySize64, process.WorkingSet64, cpu);
            }
        }
        return found;
    }
}
