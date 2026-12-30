using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WpfPanel = System.Windows.Controls.Panel;

namespace WorkChatMini;

// Drag to reorder the children of a horizontal strip: Web tabs and the bookmarks bar. The item follows the
// pointer and its neighbours change places as its middle passes them. A press without a drag stays a click.
internal sealed class StripReorder
{
    private const double StartDistance = 6;
    private readonly WpfPanel _panel;
    private readonly ScrollViewer? _scroller;
    private readonly Action<int, int> _moved;
    private readonly Action<FrameworkElement>? _dropped;
    private readonly Func<DependencyObject, bool>? _mayStart;
    private FrameworkElement? _item;
    private System.Windows.Point _start;
    private double _grab;

    internal bool Dragging { get; private set; }

    internal StripReorder(WpfPanel panel, Action<int, int> moved, Action<FrameworkElement>? dropped = null,
        ScrollViewer? scroller = null, Func<DependencyObject, bool>? mayStart = null)
    {
        (_panel, _moved, _dropped, _scroller, _mayStart) = (panel, moved, dropped, scroller, mayStart);
        panel.PreviewMouseLeftButtonDown += (_, e) => Press(e);
        panel.PreviewMouseMove += (_, e) => Follow(e);
        panel.PreviewMouseLeftButtonUp += (_, e) => e.Handled = End() || e.Handled;
        // The pressed button loses the mouse to the strip when a drag starts; only the strip's own loss counts.
        panel.LostMouseCapture += (_, e) => { if (ReferenceEquals(e.OriginalSource, panel)) End(); };
    }

    private void Press(MouseButtonEventArgs e)
    {
        End();
        DependencyObject? at = e.OriginalSource as Visual;
        if (at is null || _mayStart?.Invoke(at) == false)
            return;
        while (at is not null && !ReferenceEquals(VisualTreeHelper.GetParent(at), _panel))
            at = VisualTreeHelper.GetParent(at);
        if (at is FrameworkElement item)
            Begin(item, e.GetPosition(_panel));
    }

    private void Begin(FrameworkElement item, System.Windows.Point start) =>
        (_item, _start, _grab) = (item, start, start.X - Left(item));

    private void Follow(System.Windows.Input.MouseEventArgs e)
    {
        if (_item is null)
            return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            End();
            return;
        }
        double x = e.GetPosition(_panel).X;
        if (!Dragging)
        {
            if (Math.Abs(x - _start.X) < StartDistance)
                return;
            Dragging = true;
            _panel.CaptureMouse();
        }
        if (_scroller is { ScrollableWidth: > 0 })
        {
            double edge = e.GetPosition(_scroller).X;
            if (edge < 24 || edge > _scroller.ViewportWidth - 24)
                _scroller.ScrollToHorizontalOffset(_scroller.HorizontalOffset + (edge < 24 ? -14 : 14));
        }
        MoveTo(x);
        e.Handled = true;
    }

    private static double Left(UIElement item) => VisualTreeHelper.GetOffset(item).X;
    private static double Width(UIElement item) => item.RenderSize.Width;

    private void MoveTo(double pointer)
    {
        if (_item is not { } item || _panel.Children.IndexOf(item) is var index && index < 0)
        {
            End();
            return;
        }
        UIElement last = _panel.Children.OfType<UIElement>().Last(child => child.Visibility == Visibility.Visible);
        double left = Math.Clamp(pointer - _grab, 0, Math.Max(0, Left(last) + Width(last) - Width(item)));
        while (index > 0 && _panel.Children[index - 1] is var before && left < Left(before) + Width(before) / 2)
            Swap(item, ref index, -1);
        while (index < _panel.Children.Count - 1 && _panel.Children[index + 1] is { Visibility: Visibility.Visible } after &&
            left + Width(item) > Left(after) + Width(after) / 2)
            Swap(item, ref index, 1);
        item.RenderTransform = new TranslateTransform(left - Left(item), 0);
        WpfPanel.SetZIndex(item, 1);
    }

    private void Swap(FrameworkElement item, ref int index, int step)
    {
        _panel.Children.RemoveAt(index);
        _panel.Children.Insert(index + step, item);
        _moved(index, index + step);
        index += step;
        _panel.UpdateLayout();
    }

    // True when a drag ended, which must not count as a click.
    private bool End()
    {
        if (_item is not { } item)
            return false;
        bool dragged = Dragging;
        (_item, Dragging) = (null, false);
        item.RenderTransform = Transform.Identity;
        WpfPanel.SetZIndex(item, 0);
        if (_panel.IsMouseCaptured)
            _panel.ReleaseMouseCapture();
        if (dragged)
            _dropped?.Invoke(item);
        return dragged;
    }

    // The self-test has no mouse: the same steps, holding the item by its middle.
    internal void DragForTest(FrameworkElement item, double toX)
    {
        Begin(item, new System.Windows.Point(Left(item) + Width(item) / 2, 0));
        Dragging = true;
        MoveTo(toX);
        End();
    }
}
