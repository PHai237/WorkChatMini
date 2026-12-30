using System.IO;
using System.Text.Json;
using System.Threading;

namespace WorkChatMini;

public sealed class RecentVideoEntry
{
    public string Id { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public DateTimeOffset LastSeenUtc { get; set; }
}

public sealed class AppSettings
{
    // Width/Height are kept for compatibility/debugging; window size is driven by a preset.
    public double Width { get; set; } = 960;
    public double Height { get; set; } = 540;
    public double? Left { get; set; }
    public double? Top { get; set; }
    public string ActiveSite { get; set; } = "Messenger";
    public string WindowSizePreset { get; set; } = "1/4";
    public string WindowPositionMode { get; set; } = "BottomRight";
    public string LastNormalWindowSizePreset { get; set; } = "1/4";
    public string? ScreenDeviceName { get; set; }
    // Persistent monitor memory. Tapple learns the actual frame Windows chooses when a
    // monitor is maximized, then recognizes the same/similar resolution + DPI in later runs.
    public List<MonitorMemoryEntry> MonitorMemory { get; set; } = new();
    // Last watched YouTube videos (newest first, max 20) so one can be reopened after a reload or restart.
    public List<RecentVideoEntry> YouTubeRecentVideos { get; set; } = new();
    public bool AlwaysOnTop { get; set; } = false;
    public bool ToolbarCollapsed { get; set; } = false;
    public bool BackgroundAudioEnabled { get; set; } = false;
    // Opt-in: load an app as soon as the pointer rests on its icon. Costs RAM for apps never opened.
    public bool FastAppSwitchingEnabled { get; set; } = false;
    // Season looks come and go by date (SeasonalTheme.All). The id is the last one that was announced.
    public bool SeasonThemeEnabled { get; set; } = true;
    public string? LastSeasonGreeted { get; set; }
    // The global key that stops Tapple and opens it again (GlobalHotKey.Choices, or "Off").
    public string StopKey { get; set; } = GlobalHotKey.DefaultId;
    // Allow service-origin notifications while Tapple stays running (including tray).
    public bool ChatNotificationsEnabled { get; set; } = true;
    // Separate chat alerts. The legacy global flag is preserved for downgrade
    // compatibility and migration from 2.52.0 (not used for live policy).
    public bool MessengerNotificationsEnabled { get; set; } = true;
    public bool DiscordNotificationsEnabled { get; set; } = true;
    // User opt-in. Extension files live in a stable cache; no separate Discord login.
    public bool VencordWebEnabled { get; set; } = false;
    public string? VencordWebPackageSha256 { get; set; }
    public bool ZaloNotificationsEnabled { get; set; } = true;
    // Idle chat apps are closed and looked at every ten minutes (MainWindow.ChatRest.cs).
    // Up to 2.68.0 one switch for all three chats. Read once, then KeepOnApps holds the choice per app.
    public bool ChatRestEnabled { get; set; } = true;
    // Apps that never rest, by name. All others are released after ten minutes without use.
    public List<string> KeepOnApps { get; set; } = new();
    // Apps that are closed and stay closed until they are unlocked.
    public List<string> LockedApps { get; set; } = new();
    // "Pixel", or "Original" for each app's own icon.
    public string IconSet { get; set; } = "Pixel";
    public bool AutoUpdateEnabled { get; set; } = true;
    public string? DismissedUpdateVersion { get; set; }
    // Set once Zalo's unread marks were seen to follow a real message on this PC.
    public bool ZaloUnreadReadable { get; set; } = false;
    // Optional trusted HTTPS update feed; never silently installs updates.
    public string UpdateFeedUrl { get; set; } = string.Empty;
    // The newest version the release feed offered, so the dot on the gear survives a restart.
    public string? KnownUpdateVersion { get; set; }
    public DateTimeOffset? LastUpdateCheckUtc { get; set; }
    public string SelectedAdBlocker { get; set; } = "AdBlock";
    // 0 = Auto. Any positive value is an absolute WebView2 ZoomFactor.
    public double MessengerZoom { get; set; } = 0.0;
    public double FacebookZoom { get; set; } = 1.0;
    public double YouTubeZoom { get; set; } = 1.0;
    public double DiscordZoom { get; set; } = 0.0;
    public double ZaloZoom { get; set; } = 0.0;
    public double WebZoom { get; set; } = 1.0;

    // Per-app resource profiles. YouTube keeps the stored KeepAlive label for compatibility, but
    // runtime behavior is Smart KeepAlive: stay live for foreground/background audio, suspend when idle.
    public string MessengerResourcePolicy { get; set; } = "Balanced";
    public string FacebookResourcePolicy { get; set; } = "Aggressive";
    public string YouTubeResourcePolicy { get; set; } = "KeepAlive";
    public string DiscordResourcePolicy { get; set; } = "Balanced";
    public string ZaloResourcePolicy { get; set; } = "Balanced";

    // The generic work browser keeps at most five tab slots. Tabs are restored lazily:
    // only the selected slot creates a CoreWebView2 until the others are opened.
    public List<string> BrowserTabUrls { get; set; } = new();
    // Pinned Web tabs may still suspend when hidden, but Resource Saver never hard-hibernates
    // them. The list is positional and kept aligned with BrowserTabUrls (maximum two pins).
    // The limit only guards a damaged file; unopened tabs cost next to nothing.
    internal const int MaxBrowserTabs = 200;
    public List<bool> BrowserTabPinned { get; set; } = new();
    public int BrowserActiveTabIndex { get; set; } = 0;
    // New tab shortcuts. Null means the built-in set; an empty list means the user removed them all.
    public List<BrowserShortcutEntry>? BrowserShortcuts { get; set; }
    public bool BrowserRecentHidden { get; set; }
    public List<BrowserShortcutEntry> BrowserBookmarks { get; set; } = new();
    public bool BookmarkBarVisible { get; set; } = true;
    // WebView2 asks before it saves one and keeps it encrypted in its own profile.
    public bool SavePasswordsEnabled { get; set; } = true;

    // Story Companion foundation. API keys are never stored here; they live in DPAPI-protected
    // provider credential files under the user's Tapple data directory.
    public string StoryProvider { get; set; } = "Gemini";
    public string StoryModel { get; set; } = "gemini-3.8-flash";
    public string? StoryActiveProjectId { get; set; }

    // Startup optimization: a full browser-extension rescan is unnecessary every launch.
    public DateTimeOffset? LastAdBlockFullScanUtc { get; set; }

    public int SettingsVersion { get; set; } = 2253;

    public static string AppDataDirectory => AppRuntime.DataDirectory;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static SettingsStore? _defaultStore;

    // The store these settings were loaded from; Save() writes back to it.
    private SettingsStore? _store;

    internal bool IsSavingPaused => _store?.IsWriteProtected == true;

    private static SettingsStore DefaultStore => LazyInitializer.EnsureInitialized(ref _defaultStore, () =>
    {
        SettingsStore store = CreateStore(Path.Combine(AppDataDirectory, "settings.json"),
            message => AppLogger.Warn("SETTINGS", message));
        AppDomain.CurrentDomain.ProcessExit += (_, _) => store.Complete(TimeSpan.FromMilliseconds(750));
        return store;
    });

    internal static SettingsStore CreateStore(string path, Action<string> warn) => new(path, IsUsableJson, warn);

    public static AppSettings Load() => Load(DefaultStore);

    internal static AppSettings Load(SettingsStore store)
    {
        ParsedSettings? parsed = null;
        try
        {
            parsed = store.Load(Parse);
        }
        catch (Exception ex)
        {
            store.ReportFailure($"Settings load failed: {SettingsStore.Describe(ex)}");
        }

        AppSettings settings = parsed?.Settings ?? new AppSettings();
        settings._store = store;
        // Migration is written only after the store has decided whether writing is safe.
        if (parsed is { NeedsMigrationSave: true })
            settings.Save();
        return settings;
    }

    private static bool IsUsableJson(string json)
    {
        try { return JsonSerializer.Deserialize<AppSettings>(json) is not null; }
        catch (Exception ex) when (ex is JsonException or NotSupportedException) { return false; }
    }

    // Deserializes, normalizes and migrates. Throws when the content cannot be used.
    private static ParsedSettings Parse(string json)
    {
        AppSettings settings = JsonSerializer.Deserialize<AppSettings>(json)
            ?? throw new InvalidDataException("Settings root is null.");
        int originalSettingsVersion = settings.SettingsVersion;

        // Retire the 1/16 preset without losing existing users' window preferences.
        // Migrate both saved size values before validating the supported set.
        if (settings.WindowSizePreset == "1/16")
            settings.WindowSizePreset = "1/8";
        if (settings.LastNormalWindowSizePreset == "1/16")
            settings.LastNormalWindowSizePreset = "1/8";

        if (settings.WindowSizePreset is not ("1" or "1/8" or "1/4" or "1/2"))
            settings.WindowSizePreset = "1/4";

        if (settings.WindowPositionMode is not ("TopLeft" or "TopRight" or "BottomLeft" or "BottomRight" or "Center" or "Custom"))
            settings.WindowPositionMode = "BottomRight";

        if (originalSettingsVersion < 2244 && settings.WindowSizePreset is ("1/8" or "1/4" or "1/2"))
            settings.LastNormalWindowSizePreset = settings.WindowSizePreset;
        else if (settings.LastNormalWindowSizePreset is not ("1/8" or "1/4" or "1/2"))
            settings.LastNormalWindowSizePreset = "1/4";

        settings.YouTubeRecentVideos ??= new List<RecentVideoEntry>();
        settings.YouTubeRecentVideos = settings.YouTubeRecentVideos
            .Where(entry => entry is not null && YouTubeLinks.TryGetVideo(entry.Url, out string recentId, out _) && recentId == entry.Id)
            .Select(entry => { entry.Title ??= string.Empty; return entry; })
            .Take(20).ToList();
        settings.MonitorMemory ??= new List<MonitorMemoryEntry>();
        settings.MonitorMemory = settings.MonitorMemory
            .Where(entry => entry is not null && entry.MonitorWidthPx > 0 && entry.MonitorHeightPx > 0 && entry.DpiX > 0 && entry.DpiY > 0)
            .OrderByDescending(entry => entry.LastSeenUtc)
            .Take(12)
            .ToList();

        settings.MessengerZoom = NormalizeZoom(settings.MessengerZoom, 0.0);
        settings.FacebookZoom = NormalizeZoom(settings.FacebookZoom, 1.0);
        settings.YouTubeZoom = NormalizeZoom(settings.YouTubeZoom, 1.0);
        settings.DiscordZoom = NormalizeZoom(settings.DiscordZoom, 0.0);
        settings.ZaloZoom = NormalizeZoom(settings.ZaloZoom, 0.0);
        settings.WebZoom = NormalizeZoom(settings.WebZoom, 1.0);

        // v1.7 introduced explicit corner anchoring. Only very old settings migrate
        // to the default; later upgrades preserve the user's chosen size and position.
        if (settings.SettingsVersion < 24)
        {
            settings.WindowSizePreset = "1/4";
            settings.WindowPositionMode = "BottomRight";
            settings.Left = null;
            settings.Top = null;
        }

        settings.StopKey = GlobalHotKey.Normalize(settings.StopKey);
        if (string.IsNullOrWhiteSpace(settings.SelectedAdBlocker))
            settings.SelectedAdBlocker = "AdBlock";

        settings.MessengerResourcePolicy = NormalizePolicy(settings.MessengerResourcePolicy, "Balanced");
        settings.FacebookResourcePolicy = NormalizePolicy(settings.FacebookResourcePolicy, "Aggressive");
        // Preserve the historical setting value; runtime behavior is Smart KeepAlive and protects
        // active/background-audio playback while allowing idle YouTube to suspend.
        settings.YouTubeResourcePolicy = "KeepAlive";
        settings.DiscordResourcePolicy = NormalizePolicy(settings.DiscordResourcePolicy, "Balanced");
        settings.ZaloResourcePolicy = NormalizePolicy(settings.ZaloResourcePolicy, "Balanced");

        settings.KeepOnApps ??= new List<string>();
        if (!settings.ChatRestEnabled)
        {
            settings.KeepOnApps.AddRange(new[] { "Messenger", "Discord", "Zalo" });
            settings.ChatRestEnabled = true;
        }
        settings.KeepOnApps = settings.KeepOnApps
            .Where(name => name is "Messenger" or "Facebook" or "YouTube" or "Discord" or "Zalo" or "Web").Distinct().ToList();
        settings.LockedApps = (settings.LockedApps ?? new List<string>())
            .Where(name => name is "Messenger" or "Facebook" or "YouTube" or "Discord" or "Zalo").Distinct().ToList();
        settings.KeepOnApps.RemoveAll(settings.LockedApps.Contains);
        if (settings.IconSet != "Original")
            settings.IconSet = "Pixel";
        settings.BrowserBookmarks = WorkChatMini.BrowserBookmarks.Normalize(settings.BrowserBookmarks);
        settings.BrowserShortcuts = WorkChatMini.BrowserShortcuts.Normalize(settings.BrowserShortcuts);
        settings.BrowserTabUrls ??= new List<string>();
        settings.BrowserTabPinned ??= new List<bool>();

        // Keep URL and pin metadata aligned while filtering invalid restored slots.
        var restoredSlots = settings.BrowserTabUrls
            .Select((url, index) => new
            {
                Url = url,
                Pinned = index < settings.BrowserTabPinned.Count && settings.BrowserTabPinned[index]
            })
            .Where(slot => (string.Equals(slot.Url, "about:blank", StringComparison.OrdinalIgnoreCase) ||
                           (Uri.TryCreate(slot.Url, UriKind.Absolute, out Uri? parsed) &&
                            (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps))) &&
                           AdBlockNuisanceGuard.IsSafeToPersist(slot.Url, settings.SelectedAdBlocker))
            .Take(MaxBrowserTabs)
            .ToList();

        settings.BrowserTabUrls = restoredSlots.Select(slot => slot.Url).ToList();
        int pinBudget = 2;
        settings.BrowserTabPinned = restoredSlots
            .Select(slot => slot.Pinned && pinBudget-- > 0)
            .ToList();

        // v2.16 seeded a default Google-home tab. Earlier migration only checked slot 0,
        // so a restored Gemini/Google pair could keep the legacy Google tab forever. v2.18
        // removes exact Google-home seed slots once, while preserving searches and real pages.
        if (settings.SettingsVersion < 2180)
        {
            int legacySeedIndex = settings.BrowserTabUrls.FindIndex(IsLegacyDefaultGoogleTab);
            if (legacySeedIndex >= 0)
            {
                settings.BrowserTabUrls.RemoveAt(legacySeedIndex);
                if (legacySeedIndex < settings.BrowserTabPinned.Count)
                    settings.BrowserTabPinned.RemoveAt(legacySeedIndex);
            }
            if (settings.BrowserTabUrls.Count == 0)
            {
                settings.BrowserTabUrls.Add("about:blank");
                settings.BrowserTabPinned.Add(false);
            }
        }

        while (settings.BrowserTabPinned.Count < settings.BrowserTabUrls.Count)
            settings.BrowserTabPinned.Add(false);
        if (settings.BrowserTabPinned.Count > settings.BrowserTabUrls.Count)
            settings.BrowserTabPinned = settings.BrowserTabPinned.Take(settings.BrowserTabUrls.Count).ToList();

        settings.BrowserActiveTabIndex = settings.BrowserTabUrls.Count == 0
            ? 0
            : Math.Clamp(settings.BrowserActiveTabIndex, 0, settings.BrowserTabUrls.Count - 1);

        // Crash Guard keeps the user's tab list but avoids auto-selecting the host that was
        // active during an unclean exit. Tapple itself starts on Messenger then, and Web
        // tabs remain lazy until the user opens Web.
        if (!AppRuntime.IsSelfTest && CrashDiagnostics.PreviousRunUnclean &&
            !string.IsNullOrWhiteSpace(CrashDiagnostics.PreviousRunContext?.ActiveHost) &&
            settings.BrowserTabUrls.Count > 0)
        {
            string badHost = CrashDiagnostics.PreviousRunContext!.ActiveHost;
            int activeIndex = settings.BrowserActiveTabIndex;
            bool activeMatchesCrashHost = Uri.TryCreate(settings.BrowserTabUrls[activeIndex], UriKind.Absolute, out Uri? activeUri) &&
                                          string.Equals(activeUri.Host, badHost, StringComparison.OrdinalIgnoreCase);
            if (activeMatchesCrashHost)
            {
                int safeIndex = Enumerable.Range(0, settings.BrowserTabUrls.Count)
                    .Where(i => i != activeIndex &&
                        (!Uri.TryCreate(settings.BrowserTabUrls[i], UriKind.Absolute, out Uri? candidateUri) ||
                         !string.Equals(candidateUri.Host, badHost, StringComparison.OrdinalIgnoreCase)))
                    .DefaultIfEmpty(-1)
                    .First();
                if (safeIndex < 0)
                {
                    // Keep the restored browser at its limit: a crash-safe blank slot takes
                    // priority over the last slot.
                    if (settings.BrowserTabUrls.Count >= MaxBrowserTabs)
                    {
                        settings.BrowserTabUrls.RemoveAt(settings.BrowserTabUrls.Count - 1);
                        if (settings.BrowserTabPinned.Count > settings.BrowserTabUrls.Count)
                            settings.BrowserTabPinned.RemoveAt(settings.BrowserTabPinned.Count - 1);
                    }
                    settings.BrowserTabUrls.Insert(0, "about:blank");
                    settings.BrowserTabPinned.Insert(0, false);
                    safeIndex = 0;
                }
                settings.BrowserActiveTabIndex = safeIndex;
            }
        }

        if (settings.StoryProvider is not ("Gemini" or "OpenAI"))
            settings.StoryProvider = "Gemini";
        if (string.IsNullOrWhiteSpace(settings.StoryModel))
            settings.StoryModel = "gemini-3.8-flash";

        // One-time migration of the old shared notification switch.
        // If users opted OUT of alerts on 2.52, do not re-enable them.
        if (originalSettingsVersion < 2253 && !settings.ChatNotificationsEnabled)
        {
            settings.MessengerNotificationsEnabled = false;
            settings.DiscordNotificationsEnabled = false;
            settings.ZaloNotificationsEnabled = false;
        }
        settings.ChatNotificationsEnabled = settings.MessengerNotificationsEnabled ||
            settings.DiscordNotificationsEnabled || settings.ZaloNotificationsEnabled;
        settings.SettingsVersion = 2253;
        return new ParsedSettings(settings, originalSettingsVersion != 2253);
    }


    private static bool IsLegacyDefaultGoogleTab(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? uri))
            return false;
        string host = uri.Host.Trim().ToLowerInvariant();
        return (host == "google.com" || host == "www.google.com") && (uri.AbsolutePath == "/" || string.IsNullOrEmpty(uri.AbsolutePath));
    }

    private static string NormalizePolicy(string? value, string fallback) =>
        value is "KeepAlive" or "Balanced" or "Aggressive" ? value : fallback;

    private static double NormalizeZoom(double value, double fallback)
    {
        if (value == 0.0)
            return 0.0;
        return value >= 0.5 && value <= 2.0 ? value : fallback;
    }

    // Queues a point-in-time snapshot; disk I/O happens on the store's background writer.
    // A queued snapshot is not a confirmed save: failures are logged by the store.
    public void Save()
    {
        SettingsStore store = _store ?? DefaultStore;
        try
        {
            store.Queue(JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception ex)
        {
            // Never crash because saving failed.
            store.ReportFailure($"Settings snapshot failed: {SettingsStore.Describe(ex)}");
        }
    }

    // Waits for the newest snapshot, for deliberate exit and restart paths.
    internal static void FlushPendingWrites(TimeSpan timeout)
    {
        if (_defaultStore is { } store && !store.Flush(timeout))
            AppLogger.Warn("SETTINGS", "Latest settings were not confirmed on disk before exit.");
    }

    private sealed record ParsedSettings(AppSettings Settings, bool NeedsMigrationSave);
}
