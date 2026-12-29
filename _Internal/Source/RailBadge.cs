using System.Windows;

namespace WorkChatMini;

// The small count on a rail icon. AppIconButtonStyle draws it; empty text hides it.
public static class RailBadge
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(RailBadge), new FrameworkPropertyMetadata(string.Empty));

    public static string GetText(DependencyObject target) => (string)target.GetValue(TextProperty);

    public static void SetText(DependencyObject target, string value) => target.SetValue(TextProperty, value);
}
