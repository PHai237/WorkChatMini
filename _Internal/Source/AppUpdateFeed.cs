using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WorkChatMini;

internal sealed class AppUpdateFeedInfo
{
    public string Version { get; set; } = string.Empty;
    public string PackageUrl { get; set; } = string.Empty;
    public string PackageSha256 { get; set; } = string.Empty;
    // Base64 ECDSA P-256 (IEEE P1363) signature over version|packageUrl|sha256 (see SignaturePayload).
    public string Signature { get; set; } = string.Empty;
    // Optional and informational only: older feeds lack them and neither is covered by the signature.
    public long PackageSize { get; set; }
    // Small downloads for the latest versions. Whatever a patch builds must have this SHA-256.
    public string ExeSha256 { get; set; } = string.Empty;
    public string ExeSignature { get; set; } = string.Empty;
    public List<AppUpdatePatch>? Patches { get; set; }
    // The patch for the EXE that runs here, if there is one.
    [System.Text.Json.Serialization.JsonIgnore]
    public AppUpdatePatch? Patch { get; set; }
    public JsonElement Notes { get; set; }

    // Plain text for the Updates window. Anything unexpected in the feed is dropped, never an error.
    internal IReadOnlyList<string> ReadNotes()
    {
        if (Notes.ValueKind != JsonValueKind.Array)
            return Array.Empty<string>();
        return Notes.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => new string((item.GetString() ?? string.Empty).Where(c => !char.IsControl(c)).ToArray()).Trim())
            .Where(text => text.Length > 0)
            .Select(text => text.Length > 160 ? text[..159] + "…" : text)
            .Take(6).ToArray();
    }
}

internal sealed class AppUpdatePatch
{
    public string BaseSha256 { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public long Size { get; set; }
}

internal static class AppUpdateFeed
{
    internal const long MaxPatchBytes = 64L * 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    internal static bool IsHttps(string? value) => Uri.TryCreate(value, UriKind.Absolute, out Uri? url) &&
        url.Scheme == Uri.UriSchemeHttps && url.UserInfo.Length == 0;

    internal static async Task<AppUpdateFeedInfo> CheckAsync(string feedUrl, CancellationToken token)
    {
        if (!IsHttps(feedUrl)) throw new InvalidDataException("Update feed must use HTTPS.");
        using var client = CreateClient();
        using HttpResponseMessage response = await OpenHttpsAsync(client, new Uri(feedUrl), token);
        if (response.Content.Headers.ContentLength is > 65536)
            throw new InvalidDataException("Update feed response is too large.");
        await using Stream input = await response.Content.ReadAsStreamAsync(token);
        await using var capped = new MemoryStream();
        await CopyLimitedAsync(input, capped, 65536, token);
        capped.Position = 0;
        AppUpdateFeedInfo? feed = await JsonSerializer.DeserializeAsync<AppUpdateFeedInfo>(capped, JsonOptions, token);
        if (feed is null || !AppUpdatePackage.IsValidSha256(feed.PackageSha256) ||
            !IsHttps(feed.PackageUrl) || !AppUpdatePackage.IsNewerVersion(feed.Version, "0.0.0-preview0"))
            throw new InvalidDataException("Update feed has invalid fields.");
        // The checksum only proves the download matches the feed. When the build embeds a signing
        // key, the feed itself must also be signed, so a hijacked feed host cannot ship a package.
        string publicKey = AppRuntime.UpdatePublicKey;
        if (!string.IsNullOrWhiteSpace(publicKey) && !VerifySignature(feed, publicKey))
            throw new InvalidDataException("Update feed signature is missing or invalid.");
        return feed;
    }

    // Null whenever anything is missing or unsigned: then the full package is used, as before.
    internal static AppUpdatePatch? FindPatch(AppUpdateFeedInfo feed, string installedSha256, string publicKey)
    {
        if (!AppUpdatePackage.IsValidSha256(feed.ExeSha256) || !AppUpdatePackage.IsValidSha256(installedSha256) ||
            !string.IsNullOrWhiteSpace(publicKey) && !Verify(ExePayload(feed), feed.ExeSignature, publicKey))
            return null;
        return feed.Patches?.FirstOrDefault(patch => patch is not null && IsHttps(patch.Url) && patch.Size is > 0 and <= MaxPatchBytes &&
            string.Equals(patch.BaseSha256, installedSha256, StringComparison.OrdinalIgnoreCase));
    }

    // Looks the patch for the running EXE up, once per feed.
    internal static async Task ChoosePatchAsync(AppUpdateFeedInfo feed, CancellationToken token)
    {
        if (feed.Patches is { Count: > 0 } && Environment.ProcessPath is { } installed)
            feed.Patch = FindPatch(feed, await AppUpdatePackage.ComputeSha256Async(installed, token), AppRuntime.UpdatePublicKey);
    }

    internal static byte[] ExePayload(AppUpdateFeedInfo feed) =>
        Encoding.UTF8.GetBytes($"{feed.Version}|exe|{feed.ExeSha256.ToLowerInvariant()}");

    internal static byte[] SignaturePayload(AppUpdateFeedInfo feed) =>
        Encoding.UTF8.GetBytes($"{feed.Version}|{feed.PackageUrl}|{feed.PackageSha256.ToLowerInvariant()}");

    internal static bool VerifySignature(AppUpdateFeedInfo feed, string publicKeyBase64) =>
        Verify(SignaturePayload(feed), feed.Signature, publicKeyBase64);

    private static bool Verify(byte[] payload, string? signature, string publicKeyBase64)
    {
        if (string.IsNullOrWhiteSpace(signature)) return false;
        try
        {
            using ECDsa key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKeyBase64), out _);
            return key.VerifyData(payload, Convert.FromBase64String(signature), HashAlgorithmName.SHA256);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
        {
            return false;
        }
    }

    internal static async Task<string> DownloadAsync(AppUpdateFeedInfo feed, CancellationToken token,
        IProgress<(long Done, long Total)>? progress = null)
    {
        if (!IsHttps(feed.PackageUrl) || !AppUpdatePackage.IsValidSha256(feed.PackageSha256))
            throw new InvalidDataException("Invalid update package address or digest.");
        string path = await DownloadFileAsync(feed.PackageUrl, ".zip", AppUpdatePackage.MaxDownloadBytes, token, progress);
        try
        {
            string hash = await AppUpdatePackage.ComputeSha256Async(path, token);
            if (!hash.Equals(feed.PackageSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Downloaded ZIP SHA-256 differs from the update feed.");
            return path;
        }
        catch
        {
            Discard(path);
            throw;
        }
    }

    private static void Discard(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // The caller deletes the file and decides whether its content may be used.
    internal static async Task<string> DownloadFileAsync(string url, string extension, long limit, CancellationToken token,
        IProgress<(long Done, long Total)>? progress = null)
    {
        using var client = CreateClient();
        using HttpResponseMessage response = await OpenHttpsAsync(client, new Uri(url), token);
        if (response.Content.Headers.ContentLength > limit)
            throw new InvalidDataException("Update download is too large.");
        string folder = Path.Combine(AppUpdatePackage.WorkDirectory, "Downloads");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, Guid.NewGuid().ToString("N") + extension);
        try
        {
            await using (Stream input = await response.Content.ReadAsStreamAsync(token))
            await using (Stream output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
                await CopyLimitedAsync(input, output, limit, token, progress, response.Content.Headers.ContentLength ?? 0);
            return path;
        }
        catch
        {
            Discard(path);
            throw;
        }
    }

    private static HttpClient CreateClient() => new(new HttpClientHandler { AllowAutoRedirect = false })
    { Timeout = TimeSpan.FromMinutes(10) };

    private static async Task<HttpResponseMessage> OpenHttpsAsync(HttpClient client, Uri initial, CancellationToken token)
    {
        Uri next = initial;
        for (int redirect = 0; redirect < 6; redirect++)
        {
            if (next.Scheme != Uri.UriSchemeHttps || next.UserInfo.Length != 0)
                throw new InvalidDataException("An update address redirected away from HTTPS.");
            HttpResponseMessage response = await client.GetAsync(next, HttpCompletionOption.ResponseHeadersRead, token);
            if (response.StatusCode is HttpStatusCode.Moved or HttpStatusCode.Redirect or HttpStatusCode.RedirectMethod or
                HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                Uri? location = response.Headers.Location;
                response.Dispose();
                if (location is null) throw new InvalidDataException("Invalid update redirect.");
                next = new Uri(next, location);
                continue;
            }
            try { response.EnsureSuccessStatusCode(); }
            catch { response.Dispose(); throw; }
            return response;
        }
        throw new InvalidDataException("Too many update redirects.");
    }

    private static async Task CopyLimitedAsync(Stream input, Stream output, long limit, CancellationToken token,
        IProgress<(long Done, long Total)>? progress = null, long expected = 0)
    {
        byte[] buffer = new byte[81920];
        long total = 0, reported = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, token)) != 0)
        {
            total += read;
            if (total > limit) throw new InvalidDataException("Update exceeds the allowed size.");
            await output.WriteAsync(buffer.AsMemory(0, read), token);
            if (progress is not null && total - reported >= Math.Min(512 * 1024, Math.Max(81920, expected / 50)))
            {
                reported = total;
                progress.Report((total, expected));
            }
        }
    }
}
