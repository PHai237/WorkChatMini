namespace WorkChatMini;

// Windows ending the session (shut down, restart, sign out, an installer's restart).
// WPF raises SessionEnding while it answers WM_QUERYENDSESSION and only queues its own Shutdown
// for later, and Windows may end the process as soon as WM_ENDSESSION has been answered. So the
// state that has to survive is saved synchronously on whichever of the two messages comes first,
// and the window Closing that follows is not treated as the user's close-to-tray.
internal static class SessionLifecycle
{
    internal const int WmQueryEndSession = 0x0011;
    internal const int WmEndSession = 0x0016;

    // The save must not make Windows wait: settings get at most this long to reach the disk.
    internal static readonly TimeSpan SettingsFlushBudget = TimeSpan.FromMilliseconds(1000);

    private static int _ending;

    internal static bool IsEnding => Volatile.Read(ref _ending) != 0;
    internal static string Reason { get; private set; } = string.Empty;

    // True only for the first caller, so the save runs once whichever message arrives first.
    internal static bool TryBegin(string reason)
    {
        if (Interlocked.Exchange(ref _ending, 1) != 0)
            return false;
        Reason = reason;
        return true;
    }

    // X, Alt+F4 and the taskbar's Close hide WorkChat to the tray, unless the app or Windows is
    // ending it.
    internal static bool ShouldHideToTrayOnClose(bool appExiting, bool sessionEnding) =>
        !appExiting && !sessionEnding;

    // WM_ENDSESSION with wParam = FALSE means the session goes on (another program cancelled).
    internal static bool IsSessionEndMessage(int msg, IntPtr wParam) =>
        msg == WmEndSession && wParam != IntPtr.Zero;

    internal static string DescribeEndSessionFlags(IntPtr lParam)
    {
        long flags = lParam.ToInt64() & 0xFFFFFFFFL;
        var parts = new List<string>();
        if ((flags & 0x00000001L) != 0) parts.Add("closeapp");
        if ((flags & 0x40000000L) != 0) parts.Add("critical");
        if ((flags & 0x80000000L) != 0) parts.Add("logoff");
        return parts.Count == 0 ? "shutdown" : string.Join('+', parts);
    }

    internal static void ResetForSelfTest()
    {
        if (!AppRuntime.IsSelfTest)
            throw new InvalidOperationException("Only the self-test may reset the session state.");
        Volatile.Write(ref _ending, 0);
        Reason = string.Empty;
    }
}
