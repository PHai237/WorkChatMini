using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using WpfButton = System.Windows.Controls.Button;
using WpfImage = System.Windows.Controls.Image;

namespace WorkChatMini;

// The app rail adapts to the window's width and height. The same eight buttons are always used;
// only their size and arrangement change.
public partial class MainWindow
{
    private RailPlan? _railPlan;
    private MiniSite? _railShownSite;

    private void UpdateRailLayout()
    {
        if (SidebarRail is null || AppSwitcherExpandedPanel is null || RailCommandsPanel is null)
            return;

        double width = ActualWidth > 0 ? ActualWidth : Width;
        // Before the first layout pass the rail has no height of its own yet.
        double height = SidebarRail.ActualHeight > 0 ? SidebarRail.ActualHeight : (ActualHeight > 0 ? ActualHeight : Height) - 32;
        RailPlan plan = WorkChatResponsiveLayout.Rail(width, height);
        if (_railPlan == plan)
            return;

        double previousWidth = _railPlan?.Width ?? SidebarColumn.Width.Value;
        _railPlan = plan;
        SidebarColumn.Width = new GridLength(plan.Width);
        ArrangeRailButtons(AppSwitcherExpandedPanel, plan);
        ArrangeRailButtons(RailCommandsPanel, plan);
        foreach (WpfButton button in AppSwitcherExpandedPanel.Children.OfType<WpfButton>())
        {
            if (button.Content is WpfImage icon)
                icon.Width = icon.Height = plan.IconSize * (button.Tag is "Locked" ? 1 : RailIconScale);
        }
        _railShownSite = null;
        FollowActiveRailItem();

        // Automatic zoom follows the width left for the page, which a height change can alter too.
        if (Math.Abs(previousWidth - plan.Width) > 0.5 && IsLoaded)
            ScheduleResponsiveZoom("rail-layout", 110);
    }

    private static void ArrangeRailButtons(WrapPanel panel, RailPlan plan)
    {
        panel.Width = plan.Columns * plan.CellWidth;
        double side = (plan.CellWidth - plan.ButtonWidth) / 2;
        foreach (WpfButton button in panel.Children.OfType<WpfButton>())
        {
            button.Width = plan.ButtonWidth;
            button.Height = plan.ButtonHeight;
            button.Margin = new Thickness(side, 0, side, plan.Gap);
        }
    }

    // Scrolls to the current app once after a switch or a new layout, never against the user's scrolling.
    private void FollowActiveRailItem()
    {
        if (_railShownSite == _activeSite || RailScroller is null)
            return;
        _railShownSite = _activeSite;
        Dispatcher.BeginInvoke(new Action(ShowActiveRailItem), DispatcherPriority.Loaded);
    }

    private void ShowActiveRailItem()
    {
        if (RailScroller.ScrollableHeight <= 0)
            return;
        WpfButton button = GetSiteButton(_activeSite);
        // Extra room keeps the button clear of the scroll hints.
        button.BringIntoView(new Rect(0, -RailScrollUpButton.Height, button.ActualWidth,
            button.ActualHeight + 2 * RailScrollUpButton.Height));
    }

    private void SidebarRail_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateRailLayout();

    private void RailScroller_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        RailScrollUpButton.Visibility = RailScroller.VerticalOffset > 0.5 ? Visibility.Visible : Visibility.Collapsed;
        RailScrollDownButton.Visibility = RailScroller.VerticalOffset < RailScroller.ScrollableHeight - 0.5
            ? Visibility.Visible
            : Visibility.Collapsed;
        // A lower window leaves the current app out of view until it is brought back.
        if (e.ViewportHeightChange != 0)
            ShowActiveRailItem();
    }

    private void RailScrollUpButton_Click(object sender, RoutedEventArgs e) => ScrollRail(-1);

    private void RailScrollDownButton_Click(object sender, RoutedEventArgs e) => ScrollRail(1);

    private void ScrollRail(int direction)
    {
        double step = (_railPlan?.ButtonHeight ?? 40) + (_railPlan?.Gap ?? 3);
        RailScroller.ScrollToVerticalOffset(RailScroller.VerticalOffset + direction * step * 2);
    }
}
