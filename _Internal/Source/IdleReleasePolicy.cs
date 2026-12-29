namespace WorkChatMini;

// How long a view that nobody is looking at keeps its RAM before it is released completely.
// Released views keep only their address and load again when opened. Facebook and Web tabs go
// first because they are used least; the chat apps with alerts on are never released here.
internal static class IdleReleasePolicy
{
    internal enum Pressure { Normal, Elevated, Critical }

    // The Aggressive profile is the default for Facebook; Balanced keeps the page much longer.
    internal static TimeSpan Facebook(bool aggressive, Pressure pressure, bool windowHidden)
    {
        if (!aggressive)
            return TimeSpan.FromMinutes(pressure switch { Pressure.Critical => 5, Pressure.Elevated => 12, _ => 30 });
        return TimeSpan.FromMinutes(windowHidden ? 1 : pressure switch { Pressure.Critical => 1, Pressure.Elevated => 2, _ => 3 });
    }

    internal static TimeSpan WebTab(Pressure pressure, bool windowHidden)
    {
        TimeSpan visible = pressure switch
        {
            Pressure.Critical => TimeSpan.FromSeconds(90),
            Pressure.Elevated => TimeSpan.FromMinutes(3),
            _ => TimeSpan.FromMinutes(5)
        };
        TimeSpan hidden = TimeSpan.FromMinutes(2);
        return windowHidden && hidden < visible ? hidden : visible;
    }

    // Counted from the last time YouTube was looked at or played; a playing video is never idle.
    internal static TimeSpan YouTube(Pressure pressure, bool windowHidden, bool userAway = false) =>
        TimeSpan.FromMinutes(windowHidden || userAway ? 3 : pressure == Pressure.Critical ? 4 : 5);

    // YouTube never reloads by itself, so a page that is used for hours keeps growing. One that is still
    // on screen is loaded afresh, but only while nobody watches or works in Tapple.
    internal static readonly TimeSpan YouTubePageAge = TimeSpan.FromHours(1), YouTubeUnwatched = TimeSpan.FromMinutes(5);

    internal static bool RenewYouTube(TimeSpan pageAge, TimeSpan unwatched) =>
        pageAge >= YouTubePageAge && unwatched >= YouTubeUnwatched;
}
