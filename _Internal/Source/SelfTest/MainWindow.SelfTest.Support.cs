using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace WorkChatMini;

// Loopback-only pages, so no case needs the internet. TcpListener on 127.0.0.1 needs no URL
// reservation and raises no firewall prompt.
internal sealed class SelfTestWebServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();

    internal SelfTestWebServer()
    {
        _listener.Start();
        _ = AcceptAsync();
    }

    internal string Url(string name) => $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/{name}";

    internal static string TitleFor(string url) => $"WCM {new Uri(url).AbsolutePath.Trim('/')}";

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_stop.Token); }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }
            _ = ServeAsync(client);
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                NetworkStream stream = client.GetStream();
                var buffer = new byte[2048];
                var request = new StringBuilder();
                while (!request.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
                {
                    int read = await stream.ReadAsync(buffer, _stop.Token);
                    if (read == 0 || request.Length > 32768)
                        return;
                    request.Append(Encoding.ASCII.GetString(buffer, 0, read));
                }
                string[] first = request.ToString().Split(' ', 3);
                string target = first.Length > 1 ? first[1] : "/";
                string path = target.Split('?')[0];
                if (path == "/redirect" && target.IndexOf("?to=", StringComparison.Ordinal) is int to and >= 0)
                {
                    string location = Uri.UnescapeDataString(target[(to + 4)..]);
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(
                        $"HTTP/1.1 302 Found\r\nLocation: {location}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"), _stop.Token);
                    return;
                }
                byte[] body = Encoding.UTF8.GetBytes(
                    $"<!doctype html><meta charset=utf-8><title>WCM {path.Trim('/')}</title><p>self-test page");
                byte[] head = Encoding.ASCII.GetBytes(
                    "HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\n" +
                    $"Content-Length: {body.Length}\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(head, _stop.Token);
                await stream.WriteAsync(body, _stop.Token);
            }
            catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
                // The browser may drop a connection while a test tab closes.
            }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
    }
}

public partial class MainWindow
{
    // Pressure follows the free RAM of whichever PC runs the tests; no case may depend on it.
    private void PinSelfTestMemoryPressure()
    {
        _systemLowMemoryEnterBytes = 0;
        _systemLowMemoryExitBytes = 0;
        _systemElevatedMemoryEnterBytes = 0;
        _systemElevatedMemoryExitBytes = 0;
        _memoryPressureEnterBytes = long.MaxValue;
        _memoryPressureExitBytes = long.MaxValue;
        _memoryPressureLevel = MemoryPressureLevel.Normal;
    }

    // Every case starts from, and is returned to, the same shell: cases run alone or in any order.
    private async Task ResetSelfTestShellAsync()
    {
        if (_settingsFlyout is not null)
        {
            _settingsFlyout.IsOpen = false;
            ShowSettingsPage("root");
        }
        PinSelfTestMemoryPressure();
        _smartWakeHoverTimer.Stop();
        _smartWakeHoverSite = null;
        _settings.FastAppSwitchingEnabled = false;
        _sleepingSites.Clear();
        _hibernatedSites.Clear();
        _splitSecondarySite = null;
        _activeSite = MiniSite.Messenger;
        _settings.ActiveSite = nameof(MiniSite.Messenger);
        ResetSelfTestLinkState();
        DisposeSelfTestBrowser();
        if (!IsVisible)
            Show();
        WindowState = WindowState.Normal;
        LoadingOverlay.Visibility = Visibility.Collapsed;
        ApplySplitSurfaces();
        UpdateToolbarState();
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    // Back to "Web was never opened", without touching the hidden fallback control.
    private void DisposeSelfTestBrowser()
    {
        _browserPersistTimer?.Stop();
        foreach (BrowserTabState tab in _browserTabs.Concat(_linkCarriers).ToArray())
        {
            tab.Closing = true;
            if (tab.Initialized && tab.WebView.CoreWebView2 is { } core)
                DetachBrowserCoreHandlers(core);
            BrowserWebViewHost.Children.Remove(tab.WebView);
            tab.WebView.Dispose();
        }
        _browserTabs.Clear();
        _linkCarriers.Clear();
        _activeBrowserTab = null;
        _browserInitialized = false;
        _recentlyClosedBrowserTabs.Clear();
        _settings.BrowserTabUrls = new List<string> { "about:blank" };
        _settings.BrowserTabPinned = new List<bool> { false };
        _settings.BrowserActiveTabIndex = 0;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    // Waits for a real condition instead of sleeping a guessed time.
    private static async Task WaitUntilAsync(Func<bool> condition, string what, int timeoutMs = 10000)
    {
        long start = Stopwatch.GetTimestamp();
        while (!condition())
        {
            if (Stopwatch.GetElapsedTime(start).TotalMilliseconds > timeoutMs)
                throw new InvalidOperationException($"Timed out waiting for {what}.");
            await Task.Delay(15);
        }
    }

    private Task WaitForPageAsync(BrowserTabState tab)
    {
        string title = SelfTestWebServer.TitleFor(tab.Url);
        return WaitUntilAsync(() => tab.Initialized && !tab.NavigationInProgress &&
            tab.WebView.CoreWebView2?.DocumentTitle == title, $"page '{title}'");
    }

    // Opens the Web surface with its blank tab plus `count` local pages (max 4).
    private async Task<BrowserTabState[]> OpenSelfTestTabsAsync(int count, bool load)
    {
        SelfTestWebServer server = _selfTestServer ?? throw new SelfTestBlockedException("Local test server missing.");
        await SwitchToSiteAsync(MiniSite.Web);
        var tabs = new List<BrowserTabState>();
        for (int i = 1; i <= count; i++)
        {
            tabs.Add(await AddBrowserTabAsync(server.Url($"page{i}"), activate: false)
                ?? throw new InvalidOperationException("The tab limit was reached too early."));
        }
        if (load)
        {
            foreach (BrowserTabState tab in tabs)
            {
                await ActivateBrowserTabAsync(tab);
                await WaitForPageAsync(tab);
            }
        }
        return tabs.ToArray();
    }
}
