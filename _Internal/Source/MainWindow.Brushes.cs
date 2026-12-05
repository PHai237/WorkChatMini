using System.Windows.Media;

namespace WorkChatMini;

// Brushes used from code. Every colour comes from WorkChatTheme.xaml.
public partial class MainWindow
{
    private static readonly System.Windows.Media.Brush BrowserTabTitleActiveBrush = ThemeBrush("ShellTextBrush");
    private static readonly System.Windows.Media.Brush BrowserTabTitleInactiveBrush = ThemeBrush("ShellMutedBrush");
    private static readonly System.Windows.Media.Brush BrowserTabBackgroundActiveBrush = ThemeBrush("ShellElevatedBrush");
    private static readonly System.Windows.Media.Brush BrowserTabBackgroundInactiveBrush = ThemeBrush("ShellCanvasBrush");
    private static readonly System.Windows.Media.Brush BrowserTabBorderActiveBrush = ThemeBrush("ShellAccentOutlineBrush");
    private static readonly System.Windows.Media.Brush BrowserTabBorderInactiveBrush = ThemeBrush("ShellLineBrush");
    private static readonly System.Windows.Media.Brush BrowserTabPinActiveBrush = ThemeBrush("ShellAccentBrush");

    private static readonly System.Windows.Media.Brush HealthReadyBrush = ThemeBrush("ShellPositiveBrush");
    private static readonly System.Windows.Media.Brush HealthLoadingBrush = ThemeBrush("ShellAccentBrush");
    private static readonly System.Windows.Media.Brush HealthRecoveringBrush = ThemeBrush("ShellWarningBrush");
    private static readonly System.Windows.Media.Brush HealthErrorBrush = ThemeBrush("ShellDangerBrush");
    private static readonly System.Windows.Media.Brush HealthIdleBrush = ThemeBrush("ShellLineStrongBrush");
    private static readonly System.Windows.Media.Brush ResourceNormalBrush = ThemeBrush("ShellMutedBrush");
    private static readonly System.Windows.Media.Brush ResourceElevatedBrush = ThemeBrush("ShellWarningBrush");
    private static readonly System.Windows.Media.Brush ResourceCriticalBrush = ThemeBrush("ShellDangerBrush");

    private static System.Windows.Media.Brush ThemeBrush(string key) =>
        (System.Windows.Media.Brush)System.Windows.Application.Current.FindResource(key);
}
