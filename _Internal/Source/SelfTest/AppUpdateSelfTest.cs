using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace WorkChatMini;

internal static class AppUpdateSelfTest
{
    internal static async Task RunAsync()
    {
        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Update regression: " + message);
        }
        Require(AppUpdatePackage.IsNewerVersion("2.30.0-preview18", "2.30.0-preview17"), "preview ordering");
        Require(AppUpdatePackage.IsNewerVersion("2.30.0-preview15", "2.30.0-preview14.1"), "preview hotfix ordering");
        Require(AppUpdatePackage.IsNewerVersion("2.30.0", "2.30.0-preview18"), "stable must follow preview");
        Require(!AppUpdatePackage.IsNewerVersion("2.30.0-preview18", "2.30.0-preview18"), "same version accepted");
        Require(!AppUpdatePackage.IsNewerVersion("2.30.0-preview16", "2.30.0-preview17"), "downgrade accepted");
        Require(!AppUpdatePackage.IsNewerVersion("invalid", "2.30.0-preview17"), "invalid version accepted");
        Require(!AppUpdateFeed.IsHttps("http://example.com/latest.json"), "HTTP feed accepted");
        Require(!AppUpdateFeed.IsHttps("https://user:secret@example.com/latest.json"), "user-info feed accepted");
        Require(AppUpdateFeed.IsHttps("https://example.com/latest.json"), "HTTPS feed rejected");
        AppUpdateFeedInfo Feed(string json) => JsonSerializer.Deserialize<AppUpdateFeedInfo>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Require(Feed("{\"version\":\"9.9.9\"}").ReadNotes().Count == 0, "a feed without notes must still work");
        Require(Feed("{\"version\":\"9.9.9\",\"notes\":\"text\"}").ReadNotes().Count == 0, "malformed notes must be ignored");
        IReadOnlyList<string> notes = Feed("{\"packageSize\":5,\"notes\":[\" One \",\"\",7,\"Two\\u0007\",\"" +
            new string('x', 400) + "\"]}").ReadNotes();
        Require(notes.Count == 3 && notes[0] == "One" && notes[1] == "Two" && notes[2].Length == 160, "release notes are not cleaned");
        Require(AppUpdatePackage.HasBundledUpdater(), "single-file EXE must embed updater helper");
        // Feed signature: valid, tampered, unsigned and wrong-key cases.
        using (ECDsa signer = ECDsa.Create(ECCurve.NamedCurves.nistP256))
        using (ECDsa otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256))
        {
            string publicKey = Convert.ToBase64String(signer.ExportSubjectPublicKeyInfo());
            var signed = new AppUpdateFeedInfo
            {
                Version = "9.9.9", PackageUrl = "https://example.com/WorkChat-Update.zip",
                PackageSha256 = new string('A', 64)
            };
            signed.Signature = Convert.ToBase64String(signer.SignData(AppUpdateFeed.SignaturePayload(signed), HashAlgorithmName.SHA256));
            Require(AppUpdateFeed.VerifySignature(signed, publicKey), "valid feed signature rejected");
            Require(AppUpdateFeed.VerifySignature(new AppUpdateFeedInfo
                { Version = signed.Version, PackageUrl = signed.PackageUrl, PackageSha256 = new string('a', 64), Signature = signed.Signature },
                publicKey), "signature must not depend on checksum letter case");
            Require(!AppUpdateFeed.VerifySignature(new AppUpdateFeedInfo
                { Version = "9.9.10", PackageUrl = signed.PackageUrl, PackageSha256 = signed.PackageSha256, Signature = signed.Signature },
                publicKey), "tampered feed version accepted");
            Require(!AppUpdateFeed.VerifySignature(new AppUpdateFeedInfo
                { Version = signed.Version, PackageUrl = "https://evil.example/WorkChat-Update.zip", PackageSha256 = signed.PackageSha256, Signature = signed.Signature },
                publicKey), "tampered package URL accepted");
            Require(!AppUpdateFeed.VerifySignature(new AppUpdateFeedInfo
                { Version = signed.Version, PackageUrl = signed.PackageUrl, PackageSha256 = signed.PackageSha256 },
                publicKey), "unsigned feed accepted when a key is configured");
            Require(!AppUpdateFeed.VerifySignature(signed, Convert.ToBase64String(otherKey.ExportSubjectPublicKeyInfo())),
                "feed accepted under the wrong key");
            Require(!AppUpdateFeed.VerifySignature(signed, "not base64!"), "malformed key accepted");
        }
        Require(string.IsNullOrWhiteSpace(AppRuntime.DefaultUpdateFeedUrl) ||
                AppUpdateFeed.IsHttps(AppRuntime.DefaultUpdateFeedUrl),
                "embedded publisher update feed must use HTTPS");

        string folder = Path.Combine(AppRuntime.DataDirectory, "UpdateSelfTest", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            byte[] fakeExecutable = new byte[2048];
            RandomNumberGenerator.Fill(fakeExecutable);
            string hash = Convert.ToHexString(SHA256.HashData(fakeExecutable));
            // A structurally valid binary ZIP with deliberately wrong checksum must be rejected
            // without launching anything or accepting this fake executable.
            string invalidHashZip = Path.Combine(folder, "invalid-hash.zip");
            WritePackage(invalidHashZip, fakeExecutable, new string('A', 64), includeUnsafeEntry: false);
            await RequireRejectedAsync(invalidHashZip, "checksum mismatch was accepted");
            string unsafeZip = Path.Combine(folder, "unsafe-entry.zip");
            WritePackage(unsafeZip, fakeExecutable, hash, includeUnsafeEntry: true);
            await RequireRejectedAsync(unsafeZip, "unexpected ZIP entry was accepted");
            // Verification can succeed but the author may close Updates without
            // installing. The staged executable must be removable, without touching
            // arbitrary paths or a user-supplied ZIP.
            string pendingRoot = Path.Combine(AppUpdatePackage.WorkDirectory, "Pending");
            string stage = Path.Combine(pendingRoot, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            string stagedExe = Path.Combine(stage, "WorkChatMini.exe");
            await File.WriteAllBytesAsync(stagedExe, fakeExecutable);
            PreparedAppUpdate abandoned = new("2.30.0-preview18", stagedExe, hash);
            Require(AppUpdatePackage.DiscardPrepared(abandoned) && !Directory.Exists(stage),
                "an abandoned verified update kept its staging folder");
            string unrelated = Path.Combine(folder, "WorkChatMini.exe");
            await File.WriteAllBytesAsync(unrelated, fakeExecutable);
            Require(!AppUpdatePackage.DiscardPrepared(new PreparedAppUpdate(
                "2.30.0-preview18", unrelated, hash)) && File.Exists(unrelated),
                "staging cleanup touched a file outside Tapple Pending");
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static async Task RequireRejectedAsync(string path, string message)
    {
        bool rejected = false;
        try { await AppUpdatePackage.PrepareAsync(path, "2.30.0-preview17", CancellationToken.None); }
        catch (InvalidDataException) { rejected = true; }
        if (!rejected) throw new InvalidOperationException("Update regression: " + message);
    }

    private static void WritePackage(string path, byte[] fakeExe, string hash, bool includeUnsafeEntry)
    {
        using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using (Stream entry = zip.CreateEntry("WorkChatMini.exe").Open()) entry.Write(fakeExe);
        var manifest = new AppUpdateManifest
        {
            Version = "2.30.0-preview18", File = "WorkChatMini.exe", Sha256 = hash, Size = fakeExe.Length
        };
        using (Stream entry = zip.CreateEntry("update.json").Open())
            JsonSerializer.Serialize(entry, manifest);
        if (includeUnsafeEntry)
            zip.CreateEntry("../untrusted.ps1");
    }
}
