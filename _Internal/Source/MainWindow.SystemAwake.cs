using Microsoft.Web.WebView2.Core;
using System.Runtime.InteropServices;

namespace WorkChatMini;

public partial class MainWindow
{
    private const string YouTubePlaybackMessagePrefix = "wcm-youtube-playback:";
    private bool _youtubePlaybackActive;
    // What Windows was last asked to keep on; 0 when nothing is asked for.
    private ExecutionState _awakeRequest;

    [Flags]
    private enum ExecutionState : uint
    {
        SystemRequired = 0x00000001,
        DisplayRequired = 0x00000002,
        Continuous = 0x80000000
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern ExecutionState SetThreadExecutionState(ExecutionState esFlags);

    private async Task ConfigureYouTubePlaybackGuardAsync(CoreWebView2 core)
    {
        core.WebMessageReceived -= YouTubePlaybackGuard_WebMessageReceived;
        core.WebMessageReceived += YouTubePlaybackGuard_WebMessageReceived;
        await core.AddScriptToExecuteOnDocumentCreatedAsync(YouTubePlaybackGuardScript);
        AppLogger.Info("POWER", "YouTube playback guard installed | detector=html-video+webview-audio");
    }

    private void YouTubePlaybackGuard_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (sender is not CoreWebView2 core ||
            !_configuredCoreSites.TryGetValue(core, out MiniSite site) ||
            site != MiniSite.YouTube)
            return;

        string message;
        try
        {
            message = e.TryGetWebMessageAsString();
        }
        catch
        {
            return;
        }

        if (!message.StartsWith(YouTubePlaybackMessagePrefix, StringComparison.Ordinal))
            return;

        ReadOnlySpan<char> payload = message.AsSpan(YouTubePlaybackMessagePrefix.Length);
        bool active = payload.Length > 0 && payload[0] == '1';
        if (active == _youtubePlaybackActive)
            return;

        _youtubePlaybackActive = active;
        AppLogger.Info("POWER", $"YouTube playback state changed | active={active}");
        RecordPerformanceEvent("POWER", $"youtube playback active={active}");

        if (active && _userAwayMode)
            HandleUserReturnFromAway("youtube-playback");

        UpdateSystemAwakeGuard("youtube-playback");
    }

    private void ConfiguredCore_IsDocumentPlayingAudioChanged(object? sender, object e)
    {
        if (sender is not CoreWebView2 core ||
            !_configuredCoreSites.TryGetValue(core, out MiniSite site) ||
            site is not (MiniSite.YouTube or MiniSite.Discord))
            return;

        UpdateSystemAwakeGuard($"audio-{site}");
    }

    private void ResetYouTubePlaybackStateForNavigation()
    {
        if (!_youtubePlaybackActive)
            return;

        _youtubePlaybackActive = false;
        UpdateSystemAwakeGuard("youtube-navigation");
    }

    private bool IsYouTubePlaybackProtectionActive() =>
        _youtubePlaybackActive || IsSitePlayingAudio(MiniSite.YouTube);

    private bool IsDiscordPowerActivityActive() =>
        _discordCallActive || IsSitePlayingAudio(MiniSite.Discord);

    private bool IsSystemAwakeActivityActive() =>
        IsYouTubePlaybackProtectionActive() || IsDiscordPowerActivityActive();

    private void UpdateSystemAwakeGuard(string source)
    {
        if (_isExiting)
        {
            ReleaseSystemAwakeGuard("app-exit");
            return;
        }

        bool youtube = IsYouTubePlaybackProtectionActive();
        bool discord = IsDiscordPowerActivityActive();
        bool shouldKeepAwake = youtube || discord;
        // Music needs the PC, not the screen. The screen stays on for a call, or while the video can be seen.
        bool display = discord || (youtube && IsForegroundSite(MiniSite.YouTube));
        ExecutionState wanted = !shouldKeepAwake ? 0
            : display ? ExecutionState.SystemRequired | ExecutionState.DisplayRequired : ExecutionState.SystemRequired;
        if (wanted == _awakeRequest)
            return;

        ExecutionState previous = SetThreadExecutionState(ExecutionState.Continuous | wanted);
        if (previous == 0)
        {
            int error = Marshal.GetLastWin32Error();
            AppLogger.Warn("POWER", $"Windows awake request failed | active={shouldKeepAwake} | source={source} | win32={error}");
            return;
        }

        _awakeRequest = wanted;
        AppLogger.Info(
            "POWER",
            shouldKeepAwake
                ? $"Windows sleep/display idle blocked | source={source} | youtube={youtube} | discord={discord} | display={display}"
                : $"Windows sleep/display idle block released | source={source}");
        RecordPerformanceEvent(
            "POWER",
            shouldKeepAwake
                ? $"awake on; source={source}; youtube={youtube}; discord={discord}"
                : $"awake off; source={source}");
    }

    private void ReleaseSystemAwakeGuard(string source)
    {
        if (_awakeRequest == 0)
            return;

        ExecutionState previous = SetThreadExecutionState(ExecutionState.Continuous);
        if (previous == 0)
        {
            int error = Marshal.GetLastWin32Error();
            AppLogger.Warn("POWER", $"Windows awake release failed | source={source} | win32={error}");
            return;
        }

        _awakeRequest = 0;
        AppLogger.Info("POWER", $"Windows sleep/display idle block released | source={source}");
    }

    private const string YouTubePlaybackGuardScript = """
(() => {
  if (window.top !== window) return;
  if (window.__workChatYouTubePlaybackGuardInstalled) return;
  window.__workChatYouTubePlaybackGuardInstalled = true;

  let lastState = null;
  const post = () => {
    let active = false;
    try {
      for (const video of document.querySelectorAll('video')) {
        if (video && !video.paused && !video.ended) {
          active = true;
          break;
        }
      }
    } catch (_) { }

    if (lastState === active) return;
    lastState = active;
    try {
      window.chrome.webview.postMessage(`wcm-youtube-playback:${active ? '1' : '0'}`);
    } catch (_) { }
  };

  for (const eventName of ['play', 'playing', 'pause', 'ended', 'emptied', 'abort']) {
    document.addEventListener(eventName, post, true);
  }

  // YouTube updates its DOM continuously. Coalesce mutation bursts instead of scanning
  // every <video> on every single mutation; native playback events remain immediate.
  let mutationCheckPending = false;
  const scheduleMutationCheck = () => {
    if (mutationCheckPending) return;
    mutationCheckPending = true;
    setTimeout(() => { mutationCheckPending = false; post(); }, 250);
  };
  try {
    const observer = new MutationObserver(scheduleMutationCheck);
    observer.observe(document.documentElement || document, { childList: true, subtree: true });
  } catch (_) { }

  setInterval(post, 15000);
  queueMicrotask(post);
})();
""";
}
