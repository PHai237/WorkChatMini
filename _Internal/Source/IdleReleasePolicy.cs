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

    // Null: keep it. A visible window keeps YouTube ready unless nobody is at the PC or Windows is
    // nearly out of memory.
    internal static TimeSpan? YouTube(Pressure pressure, bool windowHidden, bool userAway = false) =>
        windowHidden || userAway ? TimeSpan.FromMinutes(3) : pressure == Pressure.Critical ? TimeSpan.FromMinutes(4) : null;
}
