using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace WorkChatMini;

internal readonly record struct ProcessCounterSample(
    long PrivateBytes, long WorkingSetBytes, long TotalProcessorTimeTicks);

// Reads one process' memory and CPU counters through its own handle. System.Diagnostics.Process
// takes a snapshot of every process and thread on the machine for each PrivateMemorySize64 /
// WorkingSet64 lookup, which made a routine resource sweep far more expensive than the numbers it read.
internal static class ProcessCounters
{
    private const uint QueryLimitedInformation = 0x1000;
    private const uint StillActive = 259;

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

    // False when the process is gone or cannot be opened. Safe on any thread.
    internal static bool TryRead(int processId, out ProcessCounterSample sample)
    {
        sample = default;
        using SafeProcessHandle process = OpenProcess(QueryLimitedInformation, false, processId);
        if (process.IsInvalid)
            return false;
        // A handle can outlive its process; an exited one must not be reported as a live zero.
        if (!GetExitCodeProcess(process, out uint exitCode) || exitCode != StillActive)
            return false;

        var memory = new MemoryCountersEx { Size = (uint)Marshal.SizeOf<MemoryCountersEx>() };
        if (!GetProcessMemoryInfo(process, ref memory, memory.Size))
            return false;
        if (!GetProcessTimes(process, out _, out _, out long kernel, out long user))
            return false;

        sample = new ProcessCounterSample(
            (long)memory.PrivateUsage, (long)memory.WorkingSetSize, Math.Max(0, kernel + user));
        return true;
    }
}
