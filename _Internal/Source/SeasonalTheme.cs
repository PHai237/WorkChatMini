using System.ComponentModel;
using WpfColor = System.Windows.Media.Color;

namespace WorkChatMini;

// One look for one stretch of the year. Pictures are in Assets/Season/<Year>/<Part>/: one 160 px icon
// per app (its tile stays 128 px, bottom centre) and its scene <app>-move.png (8 such frames side by
// side), rail.png, branch.png for the New tab page, garland-1/-2.png and tapple.ico.
// Each year has its own folder with Spring, Summer, Autumn and Winter, and is left alone once complete.
internal sealed record Season(int Year, string Part, DateTime From, DateTime Until, string Greeting,
    string Accent, string AccentSoft, string AccentOutline, string OnAccent, string Caption)
{
    internal string Id => $"{Year}/{Part}";
    internal string Name => $"{Part} {Year}";
}

// Which season shows, and its colours. The accent brushes in WorkChatTheme.xaml are bound to Colors,
// so a season comes and goes while the app runs: no update and no restart.
public static class SeasonalTheme
{
    internal static readonly string[] Parts = { "Spring", "Summer", "Autumn", "Winter" };

    // Local time; From is the first moment and Until the first moment after it. Add the next season here.
    internal static readonly IReadOnlyList<Season> All = new[]
    {
        // Mung 1 of Dinh Mui, the year of the Goat, until Lap ha, the first day of summer.
        new Season(2027, "Spring", new DateTime(2027, 2, 6), new DateTime(2027, 5, 6),
            "Chúc mừng năm mới! Spring 2027 is here.",
            Accent: "#F2C36B", AccentSoft: "#3B2E1E", AccentOutline: "#8F6C36", OnAccent: "#2B1B0C", Caption: "#2E161A")
    };

    public static SeasonColors Colors { get; } = new();
    internal static Season? Active { get; private set; }

    internal static Season? For(DateTime now) => All.FirstOrDefault(season => now >= season.From && now < season.Until);

    // The one to look at in Settings: the current season, else the next one, else the last.
    internal static Season Featured(DateTime now) => All.FirstOrDefault(season => now < season.Until) ?? All[^1];

    internal static void Activate(Season? season)
    {
        Active = season;
        Colors.Use(season);
    }
}

// Public because the binding in WorkChatTheme.xaml reads it.
public sealed class SeasonColors : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public WpfColor Accent { get; private set; }
    public WpfColor AccentSoft { get; private set; }
    public WpfColor AccentOutline { get; private set; }
    public WpfColor OnAccent { get; private set; }

    internal SeasonColors() => Use(null);

    // Indigo when there is no season.
    internal void Use(Season? season)
    {
        Accent = Read(season?.Accent ?? "#9EA5FF");
        AccentSoft = Read(season?.AccentSoft ?? "#2B2F52");
        AccentOutline = Read(season?.AccentOutline ?? "#545BA0");
        OnAccent = Read(season?.OnAccent ?? "#14152E");
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }

    internal static WpfColor Read(string text) => (WpfColor)System.Windows.Media.ColorConverter.ConvertFromString(text);
}
