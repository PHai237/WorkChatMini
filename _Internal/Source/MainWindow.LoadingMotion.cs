using System.Windows;
using System.Windows.Media.Animation;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace WorkChatMini;

// The loading overlay: the app's pixel icon, one line of text and three square dots that light in
// turn. It never claims a percentage, never delays the page, and animates only while it can be seen.
public partial class MainWindow
{
    private static readonly TimeSpan LoadingDotStep = TimeSpan.FromMilliseconds(180);
    private bool _loadingMotionRunning;

    private void LoadingOverlay_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        // A load that ends quickly never shows its text; the surface itself is there at once.
        if (LoadingOverlay.IsVisible && SystemParameters.ClientAreaAnimation)
        {
            var appear = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            appear.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            appear.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))));
            appear.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(260))));
            LoadingContent.BeginAnimation(UIElement.OpacityProperty, appear);
        }
        UpdateLoadingMotion();
    }

    // Also called when the window is minimised or restored, which leaves the overlay "visible".
    private void UpdateLoadingMotion()
    {
        bool animate = LoadingOverlay.IsVisible && WindowState != WindowState.Minimized &&
            SystemParameters.ClientAreaAnimation;
        if (animate == _loadingMotionRunning)
            return;
        _loadingMotionRunning = animate;

        int index = 0;
        foreach (Rectangle dot in LoadingDots.Children.OfType<Rectangle>())
        {
            if (!animate)
            {
                dot.BeginAnimation(UIElement.OpacityProperty, null);
                index++;
                continue;
            }
            TimeSpan start = TimeSpan.FromTicks(LoadingDotStep.Ticks * index++);
            var wave = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromTicks(LoadingDotStep.Ticks * 5),
                RepeatBehavior = RepeatBehavior.Forever
            };
            wave.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.3, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            wave.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(start)));
            wave.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.3, KeyTime.FromTimeSpan(start + LoadingDotStep)));
            // Steps need few frames; this keeps the idle cost of waiting low.
            Timeline.SetDesiredFrameRate(wave, 12);
            dot.BeginAnimation(UIElement.OpacityProperty, wave);
        }
    }
}
