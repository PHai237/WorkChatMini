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
            // A patch counts only for the installed EXE, and only with a signed result where a key is configured.
            string installed = new('C', 64);
            var small = Feed("{\"version\":\"9.9.9\",\"exeSha256\":\"" + new string('B', 64) + "\",\"patches\":[{\"baseSha256\":\"" + new string('c', 64) +
                "\",\"url\":\"https://example.com/a.patch\",\"size\":5},{\"baseSha256\":\"" + new string('D', 64) + "\",\"url\":\"http://example.com/b.patch\",\"size\":5}]}");
            Require(AppUpdateFeed.FindPatch(small, installed, "")?.Size == 5 && AppUpdateFeed.FindPatch(small, new string('E', 64), "") is null &&
                AppUpdateFeed.FindPatch(small, new string('D', 64), "") is null && AppUpdateFeed.FindPatch(signed, installed, "") is null, "the wrong patch is chosen");
            Require(AppUpdateFeed.FindPatch(small, installed, publicKey) is null, "an unsigned patch result was accepted");
            small.ExeSignature = Convert.ToBase64String(signer.SignData(AppUpdateFeed.ExePayload(small), HashAlgorithmName.SHA256));
            Require(AppUpdateFeed.FindPatch(small, installed, publicKey) is not null, "a signed patch result was refused");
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
            // A patch rebuilds the new file exactly, and nothing else than that is accepted.
            string older = Path.Combine(folder, "older.bin"), newer = Path.Combine(folder, "newer.bin"), patch = Path.Combine(folder, "a.patch");
            byte[] first = new byte[600_000];
            new Random(5).NextBytes(first);
            byte[] second = first[..200_003].Concat(new byte[] { 1, 2, 3, 4, 5 }).Concat(first[250_000..]).Concat(first[1000..9000]).ToArray();
            second[300_000] ^= 0xFF;
            await File.WriteAllBytesAsync(older, first);
            await File.WriteAllBytesAsync(newer, second);
            BinaryPatch.Create(older, newer, patch);
            Require(new FileInfo(patch).Length < 2000, "a small change makes a large patch");
            string rebuilt = Path.Combine(folder, "rebuilt.bin");
            BinaryPatch.Apply(older, patch, rebuilt, 1_000_000, CancellationToken.None);
            Require(File.ReadAllBytes(rebuilt).AsSpan().SequenceEqual(second), "a patch does not rebuild the file");
            void Refused(string from, string with, long limit, string message)
            {
                string result = Path.Combine(folder, Guid.NewGuid().ToString("N"));
                try { BinaryPatch.Apply(from, with, result, limit, CancellationToken.None); }
                catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException or InvalidOperationException) { return; }
                throw new InvalidOperationException("Update regression: " + message);
            }
            Refused(newer, patch, 1_000_000, "a patch was applied to another file");
            Refused(older, patch, 1000, "a patch may grow without limit");
            byte[] cut = File.ReadAllBytes(patch);
            string damaged = Path.Combine(folder, "damaged.patch");
            await File.WriteAllBytesAsync(damaged, cut[..(cut.Length / 2)]);
            Refused(older, damaged, 1_000_000, "half a patch was accepted");
            bool wrongResult = false;
            try { await AppUpdatePackage.PreparePatchedAsync(older, patch, "2.30.0", new string('A', 64), "2.29.0", CancellationToken.None); }
            catch (InvalidDataException) { wrongResult = true; }
            Require(wrongResult, "a patch with another result was accepted");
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
