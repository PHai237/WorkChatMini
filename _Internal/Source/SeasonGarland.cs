using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using WpfImage = System.Windows.Controls.Image;

namespace WorkChatMini;

// The string of lights on the title bar. Windows draws that bar, so the lights are a transparent window
// of their own that belongs to the main one: it moves with it, never takes the focus and lets every
// click through, so dragging and the window buttons work as before. The page keeps its full height.
internal sealed class SeasonGarland : Window
{
    // One period is one sag of the wire; the picture holds four.
    internal const double StringHeight = 22.5, Period = 72;
    private const string WindowTitle = "Tapple season lights";
    private const int PeriodsPerPicture = 4, FewestPeriods = 3;
    private const double EndSize = 13.5;
    // From the left edge of the window to its title, and the air between the title and the lights.
    private const double TitleStart = 30, Gap = 14;
    private const double ButtonsWidth = 138; // when Windows does not say where its buttons are

    private readonly Border _lights = new() { Height = StringHeight, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(EndSize / 2, 0, EndSize / 2, 0) };
    private readonly WpfImage _left = End(System.Windows.HorizontalAlignment.Left), _right = End(System.Windows.HorizontalAlignment.Right);
    private ImageSource[] _phases = Array.Empty<ImageSource>();
    private ImageBrush[] _brushes = Array.Empty<ImageBrush>();
    private int _phase;
    private double _titleWidth, _titleScale;

    internal SeasonGarland(Window owner)
    {
        Owner = owner;
        Title = WindowTitle;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ShowInTaskbar = ShowActivated = Focusable = IsHitTestVisible = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = 300;
        Height = StringHeight;
        RenderOptions.SetBitmapScalingMode(_lights, BitmapScalingMode.HighQuality);
        var layers = new Grid();
        layers.Children.Add(_lights);
        layers.Children.Add(_left);
        layers.Children.Add(_right);
        Content = layers;
        IntPtr handle = new WindowInteropHelper(this).EnsureHandle();
        SetWindowLong(handle, ExStyle, GetWindowLong(handle, ExStyle) | ClickThrough | ToolWindow | NoActivate);
    }

    internal FrameworkElement Picture => (FrameworkElement)Content;

    internal bool LetsClicksThrough =>
        (GetWindowLong(new WindowInteropHelper(this).Handle, ExStyle) & (ClickThrough | NoActivate)) == (ClickThrough | NoActivate);

    private static WpfImage End(System.Windows.HorizontalAlignment side)
    {
        var end = new WpfImage { Width = EndSize, Height = EndSize, HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Top };
        RenderOptions.SetBitmapScalingMode(end, BitmapScalingMode.HighQuality);
        return end;
    }

    internal void Dress(Season season)
    {
        _phases = new ImageSource[] { MainWindow.SeasonPicture(season, "garland-1"), MainWindow.SeasonPicture(season, "garland-2") };
        _left.Source = _right.Source = MainWindow.SeasonPicture(season, "garland-end");
        _brushes = Array.Empty<ImageBrush>();
    }

    internal void Twinkle(int phase)
    {
        _phase = phase;
        if (_brushes.Length > 0)
            _lights.Background = _brushes[phase % _brushes.Length];
    }

    // The room between the longest title the app shows and the window buttons, in screen pixels.
    internal static Int32Rect Room(Window owner, double titleWidth)
    {
        IntPtr handle = new WindowInteropHelper(owner).Handle;
        double scale = VisualTreeHelper.GetDpi(owner).DpiScaleX;
        var client = default(PixelPoint);
        if (handle == IntPtr.Zero || !ClientToScreen(handle, ref client) || !GetWindowRect(handle, out PixelRect window))
            return Int32Rect.Empty;
        // A maximised window reaches a little beyond the screen.
        int top = window.Top;
        if (owner.WindowState == WindowState.Maximized)
            top = Math.Max(top, System.Windows.Forms.Screen.FromHandle(handle).WorkingArea.Top);
        int right = client.X + (int)(owner.Content is FrameworkElement content ? content.ActualWidth * scale : 0);
        right = DwmGetWindowAttribute(handle, CaptionButtons, out PixelRect buttons, Marshal.SizeOf<PixelRect>()) == 0 &&
            buttons.Right > buttons.Left && buttons.Left > 0
                ? Math.Min(right, window.Left + buttons.Left)
                : right - (int)(ButtonsWidth * scale);
        int left = client.X + (int)((TitleStart + titleWidth + Gap) * scale);
        right -= (int)(Gap / 2 * scale);
        return right <= left || client.Y <= top ? Int32Rect.Empty : new Int32Rect(left, top, right - left, client.Y - top);
    }

    // Hangs the string over the whole room, so that both ends are at the top edge; hides it without room.
    internal void Hang(string longestTitle, bool wanted)
    {
        double scale = VisualTreeHelper.GetDpi(Owner).DpiScaleX;
        Int32Rect room = wanted ? Room(Owner, TitleWidth(longestTitle, scale)) : Int32Rect.Empty;
        double length = room.Width / scale - EndSize;
        if (room.IsEmpty || length < FewestPeriods * Period)
        {
            PutAway();
            return;
        }
        double period = length / Math.Floor(length / Period);
        _brushes = _phases.Select(picture =>
        {
            var brush = new ImageBrush(picture)
            {
                TileMode = TileMode.Tile, Stretch = Stretch.Fill, ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(0, 0, period * PeriodsPerPicture, StringHeight)
            };
            brush.Freeze();
            return brush;
        }).ToArray();
        Twinkle(_phase);
        int height = Math.Min(room.Height, (int)Math.Ceiling(StringHeight * scale));
        IntPtr handle = new WindowInteropHelper(this).Handle;
        SetWindowPos(handle, IntPtr.Zero, room.X, room.Y, room.Width, height, NoZOrder | NoActivatePosition);
        if (!IsVisible)
            Show();
    }

    // WPF's own idea of "visible" can differ from Windows' after the main window was minimised, because
    // Windows hides and shows owned windows by itself. So the real window is told as well.
    private void PutAway()
    {
        if (IsVisible)
            Hide();
        _ = ShowWindow(new WindowInteropHelper(this).Handle, 0 /* SW_HIDE */);
    }

    // Every light window Windows still knows in this process, whatever WPF believes. Self-test only.
    internal static int CountOnScreen()
    {
        int count = 0;
        IntPtr window = IntPtr.Zero;
        while ((window = FindWindowEx(IntPtr.Zero, window, null, WindowTitle)) != IntPtr.Zero)
        {
            _ = GetWindowThreadProcessId(window, out int process);
            if (process == Environment.ProcessId && IsWindowVisible(window))
                count++;
        }
        return count;
    }

    // While the window is dragged only the place changes.
    internal void Follow(string longestTitle)
    {
        if (!IsVisible)
            return;
        Int32Rect room = Room(Owner, TitleWidth(longestTitle, VisualTreeHelper.GetDpi(Owner).DpiScaleX));
        if (!room.IsEmpty)
            SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, room.X, room.Y, 0, 0, NoSize | NoZOrder | NoActivatePosition);
    }

    private double TitleWidth(string title, double scale)
    {
        if (_titleScale != scale)
        {
            var face = new Typeface(System.Windows.SystemFonts.CaptionFontFamily, System.Windows.SystemFonts.CaptionFontStyle,
                System.Windows.SystemFonts.CaptionFontWeight, FontStretches.Normal);
            _titleWidth = new FormattedText(title, System.Globalization.CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight,
                face, System.Windows.SystemFonts.CaptionFontSize, System.Windows.Media.Brushes.Black, scale).WidthIncludingTrailingWhitespace;
            _titleScale = scale;
        }
        return _titleWidth;
    }

    private const int ExStyle = -20, ClickThrough = 0x20, ToolWindow = 0x80, NoActivate = 0x08000000;
    private const uint NoSize = 0x1, NoZOrder = 0x4, NoActivatePosition = 0x10;
    private const int CaptionButtons = 5; // DWMWA_CAPTION_BUTTON_BOUNDS, relative to the window

    [StructLayout(LayoutKind.Sequential)]
    private struct PixelRect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PixelPoint { public int X, Y; }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr window, int index, int value);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClientToScreen(IntPtr window, ref PixelPoint point);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out PixelRect area);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);

    [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? className, string? title);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out PixelRect value, int size);
}
