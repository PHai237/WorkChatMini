using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using WpfImage = System.Windows.Controls.Image;

namespace WorkChatMini;

// Site icons on tabs, bookmarks and the new tab page.
public partial class MainWindow
{
    private readonly SiteIconStore _siteIcons = new(Path.Combine(AppSettings.AppDataDirectory, "SiteIcons"));

    private async void BrowserCore_FaviconChanged(object? sender, object e)
    {
        if (sender is not CoreWebView2 core || FindBrowserTabForCore(sender) is not { Private: false } tab)
            return;
        try
        {
            string page = core.Source;
            if (string.IsNullOrEmpty(core.FaviconUri))
                return;
            using Stream stream = await core.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            byte[] png = copy.ToArray();
            // The tab may have moved on while the icon was being read.
            if (tab.Closing || SiteIconStore.HostOf(core.Source) != SiteIconStore.HostOf(page) || SiteIconStore.Decode(png) is not { } icon)
                return;
            bool first = _siteIcons.Find(page) is null;
            _siteIcons.Add(page, png, icon);
            foreach (BrowserTabState shown in _browserTabs)
                RefreshBrowserTabVisual(shown);
            if (first && _settings.BrowserBookmarks.Any(bookmark => SiteIconStore.HostOf(bookmark.Url) == SiteIconStore.HostOf(page)))
                RefreshBookmarkBar();
        }
        catch (Exception ex)
        {
            AppLogger.Info("BROWSER", $"Site icon not read | tab={tab.Id} | {ex.GetType().Name}");
        }
    }

    // Tapple's own pixel icon for its apps, then the site's icon, then a plain globe.
    private FrameworkElement SmallSiteIcon(string? url, double size = 16)
    {
        ImageSource? source = PixelIconKeyFor(url ?? string.Empty) is { } key ? (ImageSource)FindResource(key) : _siteIcons.Find(url);
        if (source is null)
            return SymbolText("\uE774", size * 0.85, "ShellMutedBrush");
        var image = new WpfImage { Source = source, Width = size, Height = size };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }

    private void RefreshTabIcon(BrowserTabState tab)
    {
        if (tab.IconHost is not { } host)
            return;
        // Refreshing is frequent, so the icon is rebuilt only when it is another one.
        object key = tab.Private ? "private" : (object?)_siteIcons.Find(tab.Url) ?? SiteIconStore.HostOf(tab.Url) ?? "new";
        if (Equals(host.Tag, key))
            return;
        host.Tag = key;
        host.Child = tab.Private ? SymbolText("\uE727", 14, "ShellAccentBrush") : SmallSiteIcon(tab.IsBlank ? null : tab.Url);
    }
}
