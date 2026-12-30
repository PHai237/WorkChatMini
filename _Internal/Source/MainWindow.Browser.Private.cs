using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;

namespace WorkChatMini;

// Private tabs live in the same window and the same browser process as the others, but in WebView2's InPrivate
// profile: own cookies, no saved passwords, and nothing kept once the last private tab is closed.
// Tapple leaves them out of its history, its saved tabs, its reopen list and its log.
public partial class MainWindow
{
    private const string PrivateDownloadSource = "private-tab";
    private TextBlock? _privateNote;

    private static string LogHost(BrowserTabState? tab, string? url = null) =>
        tab is { Private: true } ? "private" : SafeHost(url ?? tab?.Url ?? string.Empty);

    // The file itself is kept and listed on the Downloads page; only the log stays silent about it.
    private static string LogFile(DownloadEntry entry) => entry.Source == PrivateDownloadSource ? "private" : entry.FileName;

    private async Task CreateTabCoreAsync(BrowserTabState tab)
    {
        if (!tab.Private)
        {
            await tab.WebView.EnsureCoreWebView2Async(_webEnvironment);
            return;
        }
        CoreWebView2ControllerOptions options = _webEnvironment!.CreateCoreWebView2ControllerOptions();
        options.IsInPrivateModeEnabled = true;
        await tab.WebView.EnsureCoreWebView2Async(_webEnvironment, options);
        // Never show a page as private when it is not.
        if (tab.WebView.CoreWebView2?.Profile.IsInPrivateModeEnabled != true)
            throw new InvalidOperationException("WebView2 did not open a private view.");
    }

    private Task OpenPrivateTabAsync(string? url = null) => AddBrowserTabAsync(url ?? "about:blank", activate: true, isPrivate: true);

    // WebView2 drops a private profile with its last view. Clearing it first leaves nothing to chance.
    private async Task EndPrivateSessionAsync(BrowserTabState closing)
    {
        if (!closing.Private || _browserTabs.Any(tab => tab.Private && !tab.Closing) ||
            closing.WebView.CoreWebView2 is not { } core || !core.Profile.IsInPrivateModeEnabled)
            return;
        try
        {
            await core.Profile.ClearBrowsingDataAsync().WaitAsync(TimeSpan.FromSeconds(5));
            AppLogger.Info("BROWSER", "Private session cleared");
        }
        catch (Exception ex)
        {
            AppLogger.Warn("BROWSER", $"Private session not cleared by request | {ex.GetType().Name}");
        }
    }

    private void ArrangePrivatePage(bool isPrivate)
    {
        if (_privateNote is null)
        {
            _privateNote = new TextBlock
            {
                Text = "Pages you open here stay out of history, and sign-ins and cookies are gone when you close the last private tab. " +
                    "Downloads and bookmarks are kept. The ad blocker does not run in private tabs.",
                TextWrapping = TextWrapping.Wrap, FontSize = SettingsSize("TextBodySize"), LineHeight = 19,
                Foreground = ThemeBrush("ShellMutedBrush"), Margin = new Thickness(4, 0, 4, 16)
            };
            BrowserNewTabContent.Children.Insert(1, _privateNote);
        }
        _privateNote.Visibility = isPrivate ? Visibility.Visible : Visibility.Collapsed;
        ((Grid)BrowserNewTabContent.Children[0]).Children.OfType<TextBlock>().First().Text = isPrivate ? "Private tab" : "New tab";
        if (isPrivate)
            BrowserRecentPanel.Visibility = Visibility.Collapsed;
        if (_bookmarkPanel is not null)
            _bookmarkPanel.Visibility = isPrivate || BookmarkBarShown ? Visibility.Collapsed : Visibility.Visible;
    }
}
