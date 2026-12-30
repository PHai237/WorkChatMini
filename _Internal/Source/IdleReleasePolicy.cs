namespace WorkChatMini;

// How long a view that nobody is looking at keeps its RAM before it is released completely.
// Released views keep only their address and load again when opened. Facebook and Web tabs go
// first because they are used least. While the PC has memory to spare everything waits ten minutes, the time the
// owner chose; only low memory shortens it. The chat apps with alerts on are never released here.
internal static class IdleReleasePolicy
{
    internal enum Pressure { Normal, Elevated, Critical }
    internal static readonly TimeSpan Unused = TimeSpan.FromMinutes(10);

    // The Aggressive profile is the default for Facebook; Balanced keeps the page much longer.
    internal static TimeSpan Facebook(bool aggressive, Pressure pressure, bool windowHidden)
    {
        if (!aggressive)
            return TimeSpan.FromMinutes(pressure switch { Pressure.Critical => 5, Pressure.Elevated => 12, _ => 30 });
        return pressure == Pressure.Normal ? Unused : TimeSpan.FromMinutes(windowHidden || pressure == Pressure.Critical ? 1 : 2);
    }

    internal static TimeSpan WebTab(Pressure pressure, bool windowHidden)
    {
        if (pressure == Pressure.Normal)
            return Unused;
        TimeSpan visible = pressure switch
        {
            Pressure.Critical => TimeSpan.FromSeconds(90),
            _ => TimeSpan.FromMinutes(3)
        };
        TimeSpan hidden = TimeSpan.FromMinutes(2);
        return windowHidden && hidden < visible ? hidden : visible;
    }

    // Counted from the last time YouTube was looked at or played; a playing video is never idle.
    internal static TimeSpan YouTube(Pressure pressure, bool windowHidden, bool userAway = false) =>
        pressure == Pressure.Normal ? Unused : TimeSpan.FromMinutes(windowHidden || userAway ? 3 : pressure == Pressure.Critical ? 4 : 5);

    // YouTube never reloads by itself, so a page that is used for hours keeps growing. One that is still
    // on screen is loaded afresh, but only while nobody watches or works in Tapple.
    internal static readonly TimeSpan YouTubePageAge = TimeSpan.FromHours(1), YouTubeUnwatched = TimeSpan.FromMinutes(5);

    internal static bool RenewYouTube(TimeSpan pageAge, TimeSpan unwatched) =>
        pageAge >= YouTubePageAge && unwatched >= YouTubeUnwatched;
}
