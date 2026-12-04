using System.IO;
using System.Text;

namespace WorkChatMini;

// Persistence and recovery regression tests. Every scenario uses its own temporary
// directory and store; the user's settings.json is never opened.
internal static class SettingsPersistenceSelfTest
{
    private const string Marker = "private-marker-7f3a";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    internal static int ScenarioCount { get; private set; }

    internal static void Verify()
    {
        (string Name, Action<Box> Run)[] scenarios =
        {
            ("first launch", FirstLaunch),
            ("round trip", RoundTrip),
            ("legacy migration", LegacyMigration),
            ("data left by retired features", RetiredFeatureData),
            ("unusable content without backup", UnusableContent),
            ("null list entry", NullListEntry),
            ("damaged primary, valid backup", DamagedPrimaryValidBackup),
            ("missing primary, valid backup", MissingPrimaryValidBackup),
            ("damaged primary and backup", DamagedBoth),
            ("locked primary with backup", LockedPrimaryWithBackup),
            ("locked primary, newer than backup", LockedPrimaryDiffersFromBackup),
            ("locked primary without backup", LockedPrimaryWithoutBackup),
            ("read access failure", ReadAccessFailure),
            ("write access failure", WriteAccessFailure),
            ("locked temporary file", LockedTemporaryFile),
            ("backup only from good data", BackupOnlyFromGoodData),
            ("unwritable backup", UnwritableBackup),
            ("repeated asynchronous saves", RepeatedSaves),
            ("shutdown drain", ShutdownDrain),
            ("stale temporary files", StaleTemporaryFiles),
            ("migration after failed load", MigrationAfterFailedLoad)
        };

        foreach ((string name, Action<Box> run) in scenarios)
        {
            using var box = new Box();
            try
            {
                run(box);
                Check(!box.Log.Any(line => line.Contains(Marker, StringComparison.Ordinal) ||
                    line.Contains(box.Directory, StringComparison.OrdinalIgnoreCase)), "log leaked content or a path");
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Settings scenario '{name}' failed: {ex.Message}", ex);
            }
        }
        ScenarioCount = scenarios.Length;
    }

    private static void FirstLaunch(Box box)
    {
        AppSettings settings = box.Load();
        Check(settings.WindowSizePreset == "1/4" && box.Files().Length == 0, "loading must not create files");
        box.Save(settings);
        Check(File.Exists(box.Primary) && box.Text(box.Backup) == box.Text(box.Primary), "first save writes file and backup");
        Check(box.Files().Length == 2, "no temporary file may remain");
    }

    private static void RoundTrip(Box box)
    {
        AppSettings settings = Sample(box);
        string saved = box.Text(box.Primary);
        AppSettings reloaded = box.Load();
        Check(reloaded.FacebookZoom == 1.5 && reloaded.VencordWebEnabled &&
              reloaded.BrowserTabUrls.SequenceEqual(settings.BrowserTabUrls) &&
              reloaded.BrowserTabPinned.SequenceEqual(new[] { true, false }), "values changed after reload");
        Check(box.Flush() && box.Text(box.Primary) == saved, "a plain load must not rewrite settings");
    }

    private static void LegacyMigration(Box box)
    {
        File.WriteAllText(box.Primary, Legacy());
        AppSettings settings = box.Load();
        Check(box.Flush(), "migration was not saved");
        Check(settings.WindowSizePreset == "1/8" && !settings.MessengerNotificationsEnabled &&
              !settings.ZaloNotificationsEnabled && settings.FacebookZoom == 1.5, "legacy values not migrated");
        Check(box.Text(box.Primary).Contains("\"SettingsVersion\": 2253", StringComparison.Ordinal), "version not upgraded");
        Check(box.Text(box.Backup) == box.Text(box.Primary), "backup differs after migration");
    }

    // Unknown members and the retired Story site must not make an existing file unreadable.
    private static void RetiredFeatureData(Box box)
    {
        AppSettings current = Sample(box);
        string saved = box.Text(box.Primary);
        string withRetired = "{\n  \"ReadingHubVisible\": true,\n  \"ReadingShelf\": [{ \"Title\": \"kept\" }],\n  " +
            saved.TrimStart()[1..].TrimStart().Replace("\"ActiveSite\": \"" + current.ActiveSite + "\"",
                "\"ActiveSite\": \"Story\"", StringComparison.Ordinal);
        File.WriteAllText(box.Primary, withRetired);
        AppSettings loaded = box.Load();
        Check(loaded.ActiveSite == "Story" && loaded.FacebookZoom == current.FacebookZoom &&
              loaded.BrowserTabUrls.SequenceEqual(current.BrowserTabUrls), "known values were lost");
        Check(box.Flush() && box.Text(box.Primary) == withRetired, "a plain load must not rewrite old data");
    }

    private static void UnusableContent(Box box)
    {
        string good = Good();
        string[] samples =
        {
            "", "   ", good[..(good.Length / 2)], "{ not json " + Marker, "null", "[]", "42",
            "\"" + Marker + "\"", new string('\0', 64), "{\"FacebookZoom\":\"" + Marker + "\"}"
        };
        foreach (string sample in samples)
        {
            box.Reset();
            File.WriteAllText(box.Primary, sample);
            AppSettings settings = box.Load();
            Check(settings.BrowserTabUrls.Count == 0, "unusable content produced values");
            settings.FacebookZoom = 1.2;
            settings.Save();
            Check(!box.Flush(), "a protected save was reported as written");
            Check(box.Text(box.Primary) == sample && !File.Exists(box.Backup), "unusable file was replaced");
            string[] copies = box.Copies();
            Check(copies.Length == 1 && box.Text(copies[0]) == sample, "damaged file was not preserved");
            box.Load();
            Check(box.Copies().Length == 1, "repeated launches duplicated the preserved copy");
        }
    }

    private static void NullListEntry(Box box)
    {
        File.WriteAllText(box.Primary, Good()[..^1] + ",\"MonitorMemory\":[null],\"YouTubeRecentVideos\":[null]}");
        AppSettings settings = box.Load();
        Check(settings.BrowserTabUrls.Count == 2 && settings.VencordWebEnabled && settings.MonitorMemory.Count == 0,
            "one null entry reset all settings");
    }

    private static void DamagedPrimaryValidBackup(Box box)
    {
        Sample(box);
        string backup = box.Text(box.Backup);
        string broken = backup[..40];
        File.WriteAllText(box.Primary, broken);
        AppSettings settings = box.Load();
        Check(settings.FacebookZoom == 1.5 && settings.BrowserTabUrls.Count == 2, "backup was not used");
        Check(box.Text(box.Primary) == backup && box.Text(box.Backup) == backup, "primary was not restored");
        Check(box.Copies().Length == 1 && box.Text(box.Copies()[0]) == broken, "damaged original was lost");
        settings.FacebookZoom = 1.25;
        box.Save(settings);
        Check(box.Load().FacebookZoom == 1.25, "saving did not resume after recovery");
    }

    private static void MissingPrimaryValidBackup(Box box)
    {
        Sample(box);
        File.Delete(box.Primary);
        Check(box.Load().BrowserTabUrls.Count == 2 && File.Exists(box.Primary), "backup was ignored");
    }

    private static void DamagedBoth(Box box)
    {
        File.WriteAllText(box.Primary, "{ primary");
        File.WriteAllText(box.Backup, "{ backup");
        AppSettings settings = box.Load();
        for (int i = 0; i < 20; i++)
        {
            settings.Save();
            Check(!box.Flush(), "protected save reported success");
        }
        Check(box.Text(box.Primary) == "{ primary" && box.Text(box.Backup) == "{ backup", "damaged files were replaced");
        Check(box.Copies().Length == 1, "damaged primary was not preserved");
        Check(box.Log.Count <= 6, "repeated failures flooded the log: " + box.Log.Count);
    }

    private static void LockedPrimaryWithBackup(Box box)
    {
        Sample(box);
        string original = box.Text(box.Primary);
        AppSettings settings;
        using (box.Lock(box.Primary))
        {
            settings = box.Load();
            Check(settings.FacebookZoom == 1.5, "backup values not used while locked");
            settings.FacebookZoom = 1.1;
            settings.Save();
            Check(!box.Flush(), "save while locked reported success");
        }
        Check(box.Text(box.Primary) == original && box.Copies().Length == 0, "a locked file was treated as damaged");
        // Readable again and identical to what was loaded: writing is safe.
        box.Save(settings);
        Check(box.Load().FacebookZoom == 1.1, "saving did not resume");
    }

    private static void LockedPrimaryDiffersFromBackup(Box box)
    {
        Sample(box);
        string newer = box.Text(box.Primary).Replace("1.5", "1.75", StringComparison.Ordinal);
        File.WriteAllText(box.Primary, newer);
        AppSettings settings;
        using (box.Lock(box.Primary))
            settings = box.Load();
        settings.Save();
        Check(!box.Flush() && box.Text(box.Primary) == newer, "newer unread data was overwritten");
    }

    private static void LockedPrimaryWithoutBackup(Box box)
    {
        File.WriteAllText(box.Primary, Good());
        AppSettings settings;
        using (box.Lock(box.Primary))
            settings = box.Load();
        Check(settings.BrowserTabUrls.Count == 0, "unexpected values");
        settings.Save();
        Check(!box.Flush() && box.Text(box.Primary) == Good(), "defaults overwrote a file that was never read");
        Check(box.Load().BrowserTabUrls.Count == 2, "next launch lost the settings");
    }

    private static void ReadAccessFailure(Box box)
    {
        // A directory at the file path makes every read fail with access denied.
        System.IO.Directory.CreateDirectory(box.Primary);
        AppSettings settings = box.Load();
        settings.Save();
        Check(!box.Flush() && System.IO.Directory.Exists(box.Primary) && box.Copies().Length == 0, "access error mishandled");
    }

    private static void WriteAccessFailure(Box box)
    {
        AppSettings settings = Sample(box);
        string original = box.Text(box.Primary);
        File.SetAttributes(box.Primary, FileAttributes.ReadOnly);
        for (int i = 0; i < 5; i++)
        {
            settings.FacebookZoom = 1.1 + i * 0.05;
            settings.Save();
            Check(!box.Flush(), "failed write reported success");
        }
        Check(box.Text(box.Primary) == original && box.Text(box.Backup) == original, "failed write damaged good data");
        Check(box.Log.Count == 1, "failure must be logged once, got " + box.Log.Count);
        Check(box.Store.SlowWriteReports == 0, "failed writes were also reported as slow writes");
        File.SetAttributes(box.Primary, FileAttributes.Normal);
        box.Save(settings);
        Check(box.Load().FacebookZoom == settings.FacebookZoom && box.Log.Count == 2, "recovery not saved or not logged");
    }

    private static void LockedTemporaryFile(Box box)
    {
        AppSettings settings = Sample(box);
        string original = box.Text(box.Primary);
        File.WriteAllText(box.Primary + ".tmp", "partial");
        using (box.Lock(box.Primary + ".tmp"))
        {
            settings.FacebookZoom = 1.9;
            settings.Save();
            Check(!box.Flush() && box.Text(box.Primary) == original, "interrupted write damaged good data");
        }
    }

    private static void BackupOnlyFromGoodData(Box box)
    {
        AppSettings settings = Sample(box);
        string backup = box.Text(box.Backup);
        foreach (string bad in new[] { "null", "{ broken", "" })
        {
            box.Store.Queue(bad);
            Check(!box.Flush() && box.Text(box.Primary) == backup && box.Text(box.Backup) == backup, "bad snapshot written");
        }
        // Damage that appears while running is preserved before the next good write.
        File.WriteAllText(box.Primary, "{ changed outside");
        box.Save(settings);
        Check(box.Copies().Length == 1 && box.Text(box.Copies()[0]) == "{ changed outside", "external damage was lost");
        Check(box.Text(box.Backup) == box.Text(box.Primary), "backup out of step");
    }

    private static void UnwritableBackup(Box box)
    {
        AppSettings settings = Sample(box);
        string backup = box.Text(box.Backup);
        File.SetAttributes(box.Backup, FileAttributes.ReadOnly);
        settings.FacebookZoom = 1.3;
        box.Save(settings);
        Check(box.Text(box.Backup) == backup && box.Log.Count == 1, "backup failure not isolated or not logged");
    }

    private static void RepeatedSaves(Box box)
    {
        AppSettings settings = Sample(box);
        for (int i = 1; i <= 300; i++)
        {
            settings.BrowserTabUrls[1] = "https://example.org/page/" + i;
            settings.Save();
        }
        Check(box.Flush(), "burst was not saved");
        Check(box.Load().BrowserTabUrls[1] == "https://example.org/page/300", "newest snapshot lost");
        Parallel.For(0, 100, _ => box.Store.Queue(Good()));
        Check(box.Flush() && box.Load().BrowserTabUrls.Count == 2, "concurrent queueing damaged the file");
        Check(box.Files().Length == 2, "temporary files remained");
    }

    private static void ShutdownDrain(Box box)
    {
        AppSettings settings = box.Load();
        settings.FacebookZoom = 1.4;
        settings.Save();
        box.Store.Complete(Wait);
        string saved = box.Text(box.Primary);
        Check(saved.Contains("\"FacebookZoom\": 1.4", StringComparison.Ordinal), "pending write lost at shutdown");
        settings.FacebookZoom = 1.9;
        settings.Save();
        Check(box.Flush() && box.Text(box.Primary) == saved, "write accepted after shutdown");
    }

    private static void StaleTemporaryFiles(Box box)
    {
        // Valid primary wins over a leftover temporary file.
        Sample(box);
        File.WriteAllText(box.Primary + ".tmp", "{ leftover");
        AppSettings settings = box.Load();
        Check(settings.BrowserTabUrls.Count == 2, "leftover temporary file replaced good data");
        box.Save(settings);
        Check(!File.Exists(box.Primary + ".tmp"), "leftover temporary file remained");

        // Interrupted first write: only a complete temporary file exists.
        box.Reset();
        File.WriteAllText(box.Primary + ".tmp", Good());
        Check(box.Load().BrowserTabUrls.Count == 2 && box.Text(box.Primary) == Good(), "complete temporary file ignored");

        box.Reset();
        File.WriteAllText(box.Primary, "{ broken");
        File.WriteAllText(box.Primary + ".tmp", Good());
        Check(box.Load().BrowserTabUrls.Count == 2 && box.Copies().Length == 1, "temporary file not used as last resort");

        box.Reset();
        File.WriteAllText(box.Primary + ".tmp", "{ partial");
        box.Save(box.Load());
        Check(File.Exists(box.Primary), "partial first write blocked saving");
    }

    private static void MigrationAfterFailedLoad(Box box)
    {
        File.WriteAllText(box.Primary, Legacy());
        using (box.Lock(box.Primary))
            box.Load();
        Check(!File.Exists(box.Backup) && box.Text(box.Primary) == Legacy(), "migration touched a locked file");

        box.Reset();
        string truncated = Legacy()[..30];
        File.WriteAllText(box.Primary, truncated);
        box.Load().Save();
        Check(!box.Flush() && box.Text(box.Primary) == truncated, "damaged legacy file was migrated over");

        box.Reset();
        File.WriteAllText(box.Primary, truncated);
        File.WriteAllText(box.Backup, Legacy());
        AppSettings recovered = box.Load();
        Check(box.Flush() && recovered.WindowSizePreset == "1/8" &&
              box.Text(box.Primary).Contains("\"SettingsVersion\": 2253", StringComparison.Ordinal),
            "legacy backup was not recovered and migrated");
    }

    private static string Good() =>
        "{\"SettingsVersion\":2253,\"VencordWebEnabled\":true,\"FacebookZoom\":1.5," +
        "\"BrowserTabUrls\":[\"https://example.org/" + Marker + "\",\"https://example.org/b\"]," +
        "\"BrowserTabPinned\":[true,false]}";

    private static string Legacy() =>
        "{\"SettingsVersion\":2200,\"WindowSizePreset\":\"1/16\",\"ChatNotificationsEnabled\":false,\"FacebookZoom\":1.5}";

    // Writes known settings through the real save path and returns the loaded instance.
    private static AppSettings Sample(Box box)
    {
        File.WriteAllText(box.Primary, Good());
        AppSettings settings = box.Load();
        box.Save(settings);
        return settings;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class Box : IDisposable
    {
        private readonly List<SettingsStore> _stores = new();
        private readonly List<string> _log = new();

        internal Box()
        {
            Directory = Path.Combine(Path.GetTempPath(), "WorkChatSettingsGuard-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(Directory);
            Store = NewStore();
        }

        internal string Directory { get; }
        internal SettingsStore Store { get; private set; }
        internal string Primary => Path.Combine(Directory, "settings.json");
        internal string Backup => Primary + ".bak";
        internal IReadOnlyList<string> Log { get { lock (_log) return _log.ToArray(); } }

        // Every load behaves like a new launch with its own store.
        internal AppSettings Load()
        {
            Store.Flush(Wait);
            Store = NewStore();
            return AppSettings.Load(Store);
        }

        internal bool Flush() => Store.Flush(Wait);

        internal void Save(AppSettings settings)
        {
            settings.Save();
            Check(Flush(), "save was not confirmed");
        }

        internal string Text(string path) => File.ReadAllText(path, Encoding.UTF8);
        internal string[] Files() => System.IO.Directory.GetFiles(Directory);
        internal string[] Copies() => System.IO.Directory.GetFiles(Directory, "settings.json.corrupt-*");
        internal FileStream Lock(string path) => new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        internal void Reset()
        {
            Store.Flush(Wait);
            foreach (string file in Files())
            {
                File.SetAttributes(file, FileAttributes.Normal);
                File.Delete(file);
            }
        }

        public void Dispose()
        {
            foreach (SettingsStore store in _stores)
                store.Complete(Wait);
            try
            {
                foreach (string file in Files())
                    File.SetAttributes(file, FileAttributes.Normal);
                System.IO.Directory.Delete(Directory, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        private SettingsStore NewStore()
        {
            SettingsStore store = AppSettings.CreateStore(Primary, line => { lock (_log) _log.Add(line); });
            _stores.Add(store);
            return store;
        }
    }
}
