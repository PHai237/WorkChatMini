using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WorkChatMini;

// The small icons of visited sites, kept on this PC so that tabs, bookmarks and the new tab page can show them
// without loading a page. They come from open pages, or from the site itself (SiteIconFetcher).
internal sealed class SiteIconStore
{
    internal const int MaxBytes = 256 * 1024, MaxFiles = 400;
    private readonly string _folder;
    private readonly Dictionary<string, ImageSource?> _known = new(StringComparer.Ordinal);

    internal SiteIconStore(string folder) => _folder = folder;

    internal static string? HostOf(string? url) =>
        !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps ? null
        : uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..].ToLowerInvariant() : uri.Host.ToLowerInvariant();

    private string FileFor(string host) =>
        Path.Combine(_folder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(host)))[..24] + ".png");

    internal ImageSource? Find(string? url)
    {
        if (HostOf(url) is not { } host)
            return null;
        if (_known.TryGetValue(host, out ImageSource? icon))
            return icon;
        try
        {
            var file = new FileInfo(FileFor(host));
            icon = file is { Exists: true, Length: <= MaxBytes } ? Decode(File.ReadAllBytes(file.FullName)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return _known[host] = icon;
    }

    internal void Add(string url, byte[] png, ImageSource icon)
    {
        if (HostOf(url) is not { } host)
            return;
        _known[host] = icon;
        try
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllBytes(FileFor(host), png);
            foreach (FileInfo old in new DirectoryInfo(_folder).GetFiles("*.png").OrderByDescending(file => file.LastWriteTimeUtc).Skip(MaxFiles))
                old.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLogger.Warn("BROWSER", $"Site icon not saved | {ex.GetType().Name}");
        }
    }

    internal void Clear()
    {
        _known.Clear();
        try { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLogger.Warn("BROWSER", $"Site icons not cleared | {ex.GetType().Name}");
        }
    }

    // Any picture Windows can read, most often an .ico with several sizes, as one PNG.
    internal static byte[]? ToPng(byte[] file, bool largest = false)
    {
        if (file.Length is 0 or > MaxBytes)
            return null;
        try
        {
            BitmapDecoder decoder = BitmapDecoder.Create(new MemoryStream(file), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            BitmapFrame best = largest ? decoder.Frames.OrderByDescending(frame => frame.PixelWidth).ThenByDescending(frame => frame.Format.BitsPerPixel).First()
                : decoder.Frames.Where(frame => frame.PixelWidth >= 32).OrderBy(frame => frame.PixelWidth)
                .ThenByDescending(frame => frame.Format.BitsPerPixel).FirstOrDefault() ?? decoder.Frames.OrderByDescending(frame => frame.PixelWidth).First();
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(best));
            var png = new MemoryStream();
            encoder.Save(png);
            return png.Length <= MaxBytes ? png.ToArray() : null;
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or ArgumentException or InvalidOperationException
            or System.Runtime.InteropServices.COMException or OverflowException)
        {
            return null;
        }
    }

    internal static ImageSource? Decode(byte[] png, int width = 32)
    {
        if (png.Length is 0 or > MaxBytes)
            return null;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = width;
            image.StreamSource = new MemoryStream(png);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or ArgumentException or InvalidOperationException
            or System.Runtime.InteropServices.COMException or OverflowException)
        {
            return null;
        }
    }
}
