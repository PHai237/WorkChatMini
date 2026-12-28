using System.Diagnostics;
using System.IO;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace WorkChatMini;

// What is left running while WorkChat is stopped: no window, no WebView2, no saved data opened.
// It only waits for the global key or the tray icon, starts WorkChat again, and leaves.
internal sealed class ParkedHost : IDisposable
{
    internal const string Argument = "--parked";
    private const string MutexName = @"Local\WorkChatMini.Parked";
    private const string OpenedEventName = @"Local\WorkChatMini.OpenedWhileParked";
    private const string AppMutexName = @"Local\WorkChatMini.Singleton";
    private static readonly IntPtr MessageOnlyParent = new(-3);

    private readonly Action _leave;
    private readonly string? _keyId;
    private Mutex? _mutex;
    private EventWaitHandle? _opened;
    private RegisteredWaitHandle? _openedWait;
    private HwndSource? _window;
    private Forms.NotifyIcon? _tray;
    private DispatcherTimer? _retry;
    private int _attempts;
    private bool _leaving;

    private ParkedHost(string? keyId, Action leave)
    {
        _keyId = keyId;
        _leave = leave;
    }

    // Null when there is nothing to wait for: WorkChat runs already, or another one is waiting.
    internal static ParkedHost? TryStart(string? keyId, Action leave)
    {
        if (Mutex.TryOpenExisting(AppMutexName, out Mutex? app))
        {
            app.Dispose();
            return null;
        }
        var mutex = new Mutex(initiallyOwned: true, MutexName, out bool first);
        if (!first)
        {
            mutex.Dispose();
            return null;
        }
        var host = new ParkedHost(keyId, leave) { _mutex = mutex };
        host.Start();
        return host;
    }

    // Called by a starting WorkChat, however it was opened, so the waiting process leaves.
    internal static bool SignalOpened()
    {
        try
        {
            if (!EventWaitHandle.TryOpenExisting(OpenedEventName, out EventWaitHandle? opened))
                return false;
            using (opened)
                return opened.Set();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Called by WorkChat as its very last step, after its own instance lock was released.
    internal static void LaunchAfterExit(string keyId)
    {
        if (OwnExecutable() is not { } executable)
            return;
        var start = new ProcessStartInfo(executable) { UseShellExecute = false };
        start.ArgumentList.Add(Argument);
        start.ArgumentList.Add(keyId);
        try { Process.Start(start)?.Dispose(); }
        catch (Exception ex) { AppLogger.Error("APP", "The waiting process could not start", ex); }
    }

    // Null for a development host such as dotnet.exe, which must not be started on its own.
    internal static string? OwnExecutable()
    {
        string? path = Environment.ProcessPath;
        return string.Equals(Path.GetFileName(path), "WorkChatMini.exe", StringComparison.OrdinalIgnoreCase) ? path : null;
    }

    private void Start()
    {
        Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
        _opened = new EventWaitHandle(false, EventResetMode.AutoReset, OpenedEventName);
        _openedWait = ThreadPool.RegisterWaitForSingleObject(_opened,
            (_, _) => dispatcher.BeginInvoke(new Action(() => Leave(open: false))),
            null, Timeout.Infinite, executeOnlyOnce: true);

        _window = new HwndSource(new HwndSourceParameters("WorkChatMini.Parked")
        {
            ParentWindow = MessageOnlyParent, Width = 0, Height = 0, WindowStyle = 0
        });
        _window.AddHook(WndProc);

        System.Drawing.Icon icon = System.Drawing.SystemIcons.Application;
        try { icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? icon; }
        catch (Exception ex) when (ex is IOException or ArgumentException) { }
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open WorkChat", null, (_, _) => Leave(open: true));
        menu.Items.Add("Exit", null, (_, _) => Leave(open: false));
        _tray = new Forms.NotifyIcon
        {
            Icon = icon, Visible = true, ContextMenuStrip = menu, Text = "WorkChat Mini (stopped)"
        };
        _tray.DoubleClick += (_, _) => Leave(open: true);

        if (!TryKey())
        {
            _retry = new DispatcherTimer { Interval = GlobalHotKey.RetryDelay };
            _retry.Tick += (_, _) => { if (TryKey()) _retry?.Stop(); };
            _retry.Start();
        }
    }

    // True when there is nothing more to try.
    private bool TryKey()
    {
        if (_leaving || _window is null || _tray is null || GlobalHotKey.Find(_keyId) is null)
            return true;
        bool last = ++_attempts >= GlobalHotKey.PreferredAttempts;
        if (GlobalHotKey.TryRegister(_window.Handle, _keyId, allowFallback: last) is { } choice)
        {
            _tray.Text = $"WorkChat Mini (stopped) - {choice.Label} to open";
            ProcessMemoryTrimmer.Trim();
            return true;
        }
        return last;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == GlobalHotKey.WmHotKey && wParam.ToInt32() == GlobalHotKey.Id)
        {
            handled = true;
            Leave(open: true);
        }
        return IntPtr.Zero;
    }

    private void Leave(bool open)
    {
        if (_leaving)
            return;
        _leaving = true;
        // The key and the lock are free before WorkChat starts, so it can take the key at once.
        Dispose();
        if (open && OwnExecutable() is { } executable)
        {
            try { Process.Start(new ProcessStartInfo(executable) { UseShellExecute = false })?.Dispose(); }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"WorkChat could not be opened.\n\nDetails: {ex.Message}", "WorkChat Mini");
            }
        }
        _leave();
    }

    public void Dispose()
    {
        _retry?.Stop();
        _openedWait?.Unregister(null);
        _openedWait = null;
        _opened?.Dispose();
        _opened = null;
        if (_window is { } window)
        {
            _window = null;
            GlobalHotKey.Unregister(window.Handle);
            window.RemoveHook(WndProc);
            window.Dispose();
        }
        if (_tray is { } tray)
        {
            _tray = null;
            tray.Visible = false;
            tray.Dispose();
        }
        if (_mutex is { } mutex)
        {
            _mutex = null;
            try { mutex.ReleaseMutex(); } catch (ApplicationException) { }
            mutex.Dispose();
        }
    }
}
