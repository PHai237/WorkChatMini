using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WpfBrush = System.Windows.Media.Brush;
using WpfButton = System.Windows.Controls.Button;

namespace WorkChatMini;

// Small borderless dialog in the Quiet Workspace look: a title that can be dragged, the content, and
// a row of actions. Escape always means "leave things as they are".
internal class ThemedDialog : Window
{
    private readonly WrapPanel _actions = new() { HorizontalAlignment = System.Windows.HorizontalAlignment.Right };

    protected StackPanel Body { get; } = new();

    protected ThemedDialog(Window owner, string title, double preferredWidth)
    {
        Title = title;
        // A hidden owner (WorkChat in the tray) can neither centre nor parent a dialog.
        if (owner.IsVisible && owner.WindowState != WindowState.Minimized)
        {
            Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Width = WorkChatResponsiveLayout.DialogWidth(owner.ActualWidth, preferredWidth);
            MaxHeight = Math.Max(WorkChatResponsiveLayout.DialogHeight(owner.ActualHeight, 640), 260);
            ShowInTaskbar = false;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Width = preferredWidth;
            MaxHeight = SystemParameters.WorkArea.Height - 40;
            Topmost = true;
        }
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        FontFamily = owner.FontFamily;

        var header = new Border
        {
            Background = System.Windows.Media.Brushes.Transparent,
            Padding = new Thickness(0, 0, 0, 8),
            Child = new TextBlock
            {
                Text = title, Foreground = Theme("ShellTextBrush"), FontSize = Number("TextTitleSize"),
                FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
            }
        };
        header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        };

        var layout = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(_actions, Dock.Bottom);
        layout.Children.Add(header);
        layout.Children.Add(_actions);
        // The actions stay reachable; only the content scrolls in a low window.
        layout.Children.Add(new ScrollViewer
        {
            Content = Body, Focusable = false,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        });
        Content = new Border
        {
            Background = Theme("ShellSurfaceBrush"),
            BorderBrush = Theme("ShellLineStrongBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)System.Windows.Application.Current.FindResource("RadiusPanel"),
            Padding = new Thickness(20, 16, 20, 16),
            Margin = new Thickness(8),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = System.Windows.Media.Colors.Black, BlurRadius = 18, ShadowDepth = 4, Opacity = 0.4
            },
            Child = layout
        };
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Close();
        };
    }

    protected TextBlock AddText(string text, string brush = "ShellMutedBrush", double bottom = 12)
    {
        var block = new TextBlock
        {
            Text = text, Foreground = Theme(brush), FontSize = Number("TextBodySize"),
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, bottom)
        };
        Body.Children.Add(block);
        return block;
    }

    // primaryBrush fills the button. The brush says whether the action is routine or loses something.
    protected WpfButton AddAction(string text, string? primaryBrush = null)
    {
        var button = new WpfButton
        {
            Content = text, MinWidth = 94, Margin = new Thickness(8, 8, 0, 0),
            Style = (Style)System.Windows.Application.Current.FindResource("ModernDialogButton")
        };
        if (primaryBrush is not null)
        {
            button.Background = Theme(primaryBrush);
            button.BorderBrush = Theme(primaryBrush);
            button.Foreground = Theme("ShellOnAccentBrush");
        }
        _actions.Children.Add(button);
        return button;
    }

    protected static WpfBrush Theme(string key) => (WpfBrush)System.Windows.Application.Current.FindResource(key);

    protected static double Number(string key) => (double)System.Windows.Application.Current.FindResource(key);
}
