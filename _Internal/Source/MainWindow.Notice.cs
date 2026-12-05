using Microsoft.Web.WebView2.Core;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Threading;

namespace WorkChatMini;

// One short status line under the views, with at most one action the user may choose.
public partial class MainWindow
{
    private static readonly TimeSpan NoticeDuration = TimeSpan.FromSeconds(7);
    private static readonly TimeSpan NoticeActionDuration = TimeSpan.FromSeconds(20);
    private DispatcherTimer? _noticeTimer;
    private Func<Task>? _noticeAction;

    private void ShowNotice(string message, string? actionLabel = null, Func<Task>? action = null)
    {
        if (_isExiting)
            return;
        _noticeAction = actionLabel is null ? null : action;
        NoticeText.Text = message;
        NoticeActionButton.Content = actionLabel;
        NoticeActionButton.Visibility = _noticeAction is null ? Visibility.Collapsed : Visibility.Visible;
        NoticeBar.Visibility = Visibility.Visible;
        if (_noticeTimer is null)
        {
            _noticeTimer = new DispatcherTimer(DispatcherPriority.Background);
            _noticeTimer.Tick += (_, _) => HideNotice();
        }
        _noticeTimer.Stop();
        _noticeTimer.Interval = _noticeAction is null ? NoticeDuration : NoticeActionDuration;
        _noticeTimer.Start();
        UIElementAutomationPeer.FromElement(NoticeText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void HideNotice()
    {
        _noticeTimer?.Stop();
        _noticeAction = null;
        NoticeBar.Visibility = Visibility.Collapsed;
    }

    private void NoticeActionButton_Click(object sender, RoutedEventArgs e)
    {
        Func<Task>? action = _noticeAction;
        HideNotice();
        if (action is not null)
            DispatchLink(action);
    }

    private void NoticeCloseButton_Click(object sender, RoutedEventArgs e) => HideNotice();

    // A companion window reports on its own header: the main window may be out of sight.
    private void ShowLinkNotice(LinkSurface surface, CoreWebView2? core, string message)
    {
        if (surface == LinkSurface.Companion && core is not null &&
            _companionCores.TryGetValue(core, out WorkChatCompanionWindow? companion))
        {
            companion.ShowStatus(message);
            return;
        }
        ShowNotice(message);
    }
}
