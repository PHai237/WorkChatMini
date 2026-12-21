namespace WorkChatMini;

// Decides when a KeepAlive chat view (alerts on) may use MemoryUsageTargetLevel.Low.
// Normal applies at once. Low applies only after the view has stayed in the background for
// LowTargetHold, so switching back and forth between apps does not make the renderer purge
// and rebuild its caches each time. Under memory pressure the hold is skipped, as before.
internal static class KeepAliveMemoryTargetPolicy
{
    internal static readonly TimeSpan LowTargetHold = TimeSpan.FromMinutes(3);

    internal static bool UseLowTarget(
        bool needsNormal, bool underMemoryPressure, DateTimeOffset? backgroundSince, DateTimeOffset now) =>
        !needsNormal &&
        (underMemoryPressure || (backgroundSince is DateTimeOffset since && now - since >= LowTargetHold));
}
