using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace WorkChatMini;

// Asks a site itself for its icon, for bookmarks and tabs whose page is not loaded. No other service learns
// about it, and no cookies are sent: it is the same request every browser makes for /favicon.ico.
internal sealed class SiteIconFetcher
{
    private const int MaxPageBytes = 512 * 1024, MaxCandidates = 4;
    private readonly Func<Uri, int, CancellationToken, Task<(byte[] Body, Uri From)?>> _read;

    internal SiteIconFetcher(Func<Uri, int, CancellationToken, Task<(byte[] Body, Uri From)?>>? read = null) => _read = read ?? ReadAsync;

    // Public web addresses only: not this PC, not a device on the home network.
    internal static bool MayAsk(string? url, out Uri page)
    {
        page = null!;
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort ||
            uri.HostNameType != UriHostNameType.Dns || !uri.Host.Contains('.') || uri.UserInfo.Length > 0 ||
            uri.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
            return false;
        page = uri;
        return true;
    }

    // A PNG and the way it was found, or null.
    internal async Task<(byte[] Png, string How)?> FetchAsync(Uri page, CancellationToken token)
    {
        var root = new Uri(page.GetLeftPart(UriPartial.Authority) + "/");
        if (await ReadPngAsync(new Uri(root, "favicon.ico"), token) is { } direct)
            return (direct, "favicon.ico");
        // A sign-in page on another host would only offer that host's icon.
        if (await _read(root, MaxPageBytes, token) is not { } html || !html.From.Host.Equals(root.Host, StringComparison.OrdinalIgnoreCase))
            return null;
        foreach (Uri icon in IconLinks(System.Text.Encoding.UTF8.GetString(html.Body), html.From).Take(MaxCandidates))
            if (await ReadPngAsync(icon, token) is { } linked)
                return (linked, "page link");
        return null;
    }

    // The best picture for an app's own icon: everything its page names, and the usual file.
    internal async Task<byte[]?> FetchLargestAsync(Uri page, CancellationToken token)
    {
        var icons = new List<Uri>();
        if (await _read(page, MaxPageBytes * 4, token) is { } html && SameSite(html.From.Host, page.Host))
            icons.AddRange(IconLinks(System.Text.Encoding.UTF8.GetString(html.Body), html.From).Distinct().Take(8));
        icons.Add(new Uri(page, "/favicon.ico"));
        (byte[] Png, int Width)? best = null;
        foreach (Uri icon in icons)
        {
            if (await _read(icon, SiteIconStore.MaxBytes, token) is not { } file || SiteIconStore.ToPng(file.Body, largest: true) is not { } png)
                continue;
            // The width stands at a fixed place in every PNG.
            int width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16));
            if (best is null || width > best.Value.Width)
                best = (png, width);
        }
        return best?.Png;
    }

    private static bool SameSite(string one, string other)
    {
        static string Domain(string host) => string.Join('.', host.ToLowerInvariant().Split('.').TakeLast(2));
        return Domain(one) == Domain(other);
    }

    internal static IEnumerable<Uri> IconLinks(string html, Uri page)
    {
        foreach (Match link in Regex.Matches(html, "<link\\b[^>]{0,2000}>", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))
        {
            string Attribute(string name) =>
                Regex.Match(link.Value, $"\\b{name}\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s>]+))", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)) is { Success: true } found
                    ? found.Groups.Values.Skip(1).First(group => group.Success).Value : string.Empty;
            string[] kinds = Attribute("rel").ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            string address = System.Net.WebUtility.HtmlDecode(Attribute("href"));
            if ((kinds.Contains("icon") || kinds.Contains("apple-touch-icon")) && address.Length > 0 &&
                !address.Contains(".svg", StringComparison.OrdinalIgnoreCase) &&
                Uri.TryCreate(page, address, out Uri? icon) && MayAsk(icon.AbsoluteUri, out _))
                yield return icon;
        }
    }

    private async Task<byte[]?> ReadPngAsync(Uri icon, CancellationToken token) =>
        await _read(icon, SiteIconStore.MaxBytes, token) is { } file ? SiteIconStore.ToPng(file.Body) : null;

    private static readonly Lazy<HttpClient> Client = new(() =>
    {
        // A redirect from https to http is refused by the handler itself.
        var client = new HttpClient(new HttpClientHandler { UseCookies = false, MaxAutomaticRedirections = 5 }) { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Tapple");
        return client;
    });

    private static async Task<(byte[] Body, Uri From)?> ReadAsync(Uri address, int limit, CancellationToken token)
    {
        try
        {
            using HttpResponseMessage response = await Client.Value.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, token);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > limit)
                return null;
            await using Stream input = await response.Content.ReadAsStreamAsync(token);
            var body = new MemoryStream();
            byte[] buffer = new byte[16384];
            int read;
            while ((read = await input.ReadAsync(buffer, token)) > 0)
            {
                if (body.Length + read > limit)
                    return null;
                body.Write(buffer, 0, read);
            }
            return (body.ToArray(), response.RequestMessage?.RequestUri ?? address);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException && !token.IsCancellationRequested)
        {
            return null;
        }
    }
}
