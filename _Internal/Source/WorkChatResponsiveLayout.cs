namespace WorkChatMini;

// Rail geometry for one window size. Buttons in two columns are spaced by 1 DIP on each side.
internal readonly record struct RailPlan(int Columns, double Width, double ButtonWidth, double ButtonHeight,
    double IconSize, double Gap)
{
    internal const double AppsTop = 6;
    // Divider, its margins and the bottom inset around the Split and Settings commands.
    internal const double CommandsChrome = 16;
    internal const int Apps = 6;

    internal double CellWidth => Columns > 1 ? ButtonWidth + 2 : ButtonWidth;
    internal double AppsHeight => AppsTop + Math.Ceiling((double)Apps / Columns) * (ButtonHeight + Gap);
    internal double CommandsHeight => CommandsChrome + (Columns > 1 ? 1 : 2) * (ButtonHeight + Gap);
    internal double FullHeight => AppsHeight + CommandsHeight;
}

internal readonly record struct BrowserStripPlan(double CurrentWidth, double OtherWidth, bool Overflow);

// All values are WPF device-independent pixels (DIPs), not physical pixels.
// The runtime uses these same limits; the Quick Self-Test exercises them
// at many window sizes and DPI scales without resizing live WebViews.
internal static class WorkChatResponsiveLayout
{
    internal const double CompactRailBreakpoint = 520;
    internal const double SplitBreakpoint = 760;

    internal static bool UseAppMenu(double width) => width < CompactRailBreakpoint;
    internal static bool CanShowSplit(double width) => width >= SplitBreakpoint;
    // Compact screens keep the app rail; only its width changes (no redundant top Apps menu).
    internal static double RailWidth(double width) => UseAppMenu(width) ? 46 : 52;

    // The rail holds six apps and two commands. As the window gets lower it first tightens, then
    // uses two columns where there is width to spare, and only then scrolls the apps.
    internal static RailPlan Rail(double width, double height)
    {
        double single = RailWidth(width);
        var regular = new RailPlan(1, single, single - 6, 40, 28, 3);
        if (height >= regular.FullHeight)
            return regular;
        var dense = new RailPlan(1, single, single - 6, 34, 24, 1);
        if (height >= dense.FullHeight || UseAppMenu(width))
            return dense;
        return new RailPlan(2, 80, 36, 34, 24, 1);
    }
    // Web toolbar: below this width Forward and Reload move into the tools menu so the address
    // keeps most of the row.
    internal static bool UseCompactBrowserBar(double surfaceWidth) => surfaceWidth < 420;

    // Web tabs share the row beside "New tab". When even the narrowest tabs do not fit, the strip
    // scrolls and a list of all tabs takes one more button.
    internal static BrowserStripPlan BrowserStrip(double rowWidth, int count)
    {
        const double spacing = 5, newTabButton = 34, listButton = 34, widest = 178;
        double narrowest = UseCompactBrowserBar(rowWidth) ? 88 : 116;
        const double current = 124;
        count = Math.Max(1, count);
        double room = rowWidth - newTabButton;
        bool overflow = (count - 1) * (narrowest + spacing) + current + spacing > room;
        if (overflow)
            room -= listButton;
        double currentWidth = Math.Clamp(Math.Floor(room / count - spacing), current, widest);
        double otherWidth = count == 1 ? currentWidth
            : Math.Clamp(Math.Floor((room - currentWidth - spacing) / (count - 1) - spacing), narrowest, widest);
        return new BrowserStripPlan(currentWidth, otherWidth, overflow);
    }

    internal static double TitleMaxWidth(double width) => Math.Clamp(width * 0.27, 105, 220);

    internal static double PanelHeight(double windowHeight) =>
        Math.Clamp((windowHeight - 76) * 0.46, 72, 270);

    internal static double DialogWidth(double ownerWidth, double preferred, double minimum = 300) =>
        Math.Min(preferred, Math.Max(minimum, ownerWidth - 24));

    internal static double DialogHeight(double ownerHeight, double preferred, double minimum = 190) =>
        Math.Min(preferred, Math.Max(minimum, ownerHeight - 24));
}
