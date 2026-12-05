using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace WorkChatMini;

// Owns one settings file: coalesced background writes, a last-known-good copy and recovery.
// Log messages never contain file content or full paths.
internal sealed class SettingsStore
{
    private const long RepeatLogIntervalMs = 60_000;
    private static readonly int[] RetryDelaysMs = { 40, 120 };
    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly string _path;
    private readonly Func<string, bool> _isUsable;
    private readonly Action<string> _warn;

    // Writer queue (single slot: only the newest snapshot matters).
    private readonly object _queueGate = new();
    private Thread? _writer;
    private string? _pending;
    private bool _writing;
    private bool _closed;
    private bool _lastWriteSucceeded = true;

    // File access and write protection.
    private readonly object _fileGate = new();
    private volatile bool _protected; // Read without _fileGate so the UI never waits on file I/O.
    private byte[]? _resumeOnlyIfFileEquals;

    private readonly object _logGate = new();
    private bool _failureLogged;
    private long _lastFailureLogTick;
    private int _suppressedFailures;

    internal int SlowWriteReports { get; private set; }

    // True while saving is refused to avoid replacing a file that could not be read.
    internal bool IsWriteProtected => _protected;

    internal SettingsStore(string path, Func<string, bool> isUsable, Action<string> warn)
    {
        _path = path;
        _isUsable = isUsable;
        _warn = warn;
    }

    private string BackupPath => _path + ".bak";

    // Returns null when defaults must be used. parse must throw for content that is not usable.
    internal T? Load<T>(Func<string, T> parse) where T : class
    {
        Flush(TimeSpan.FromSeconds(2));
        lock (_fileGate)
        {
            _protected = false;
            _resumeOnlyIfFileEquals = null;

            FileSnapshot primary = Read(_path);
            T? value = Parse(primary, parse, "settings file");
            if (value is not null)
            {
                SyncBackup(primary.Bytes!);
                return value;
            }

            FileSnapshot backup = Read(BackupPath);
            T? recovered = Parse(backup, parse, "backup");

            if (primary.IsUnreadable)
            {
                // Locked or access denied is not corruption. Leave the file alone; saving resumes
                // only if it becomes readable and still equals the copy loaded here.
                Protect(recovered is null ? null : backup.Bytes);
                return recovered;
            }

            bool originalSafe = primary.Bytes is null || Preserve(primary.Bytes);
            FileSnapshot source = backup;
            string sourceName = "backup";
            FileSnapshot temporary = default;
            if (recovered is null && !backup.IsUnreadable)
            {
                temporary = Read(_path + ".tmp");
                recovered = Parse(temporary, parse, "temporary file");
                source = temporary;
                sourceName = "temporary file";
            }

            if (recovered is not null)
            {
                if (!originalSafe)
                {
                    Protect(null);
                    return recovered;
                }

                try
                {
                    WriteDurable(_path, source.Bytes!);
                    SyncBackup(source.Bytes!);
                    _warn($"Settings recovered from {sourceName}.");
                }
                catch (Exception ex)
                {
                    _warn($"Settings loaded from {sourceName}; restoring the file failed: {Describe(ex)}");
                }
                return recovered;
            }

            // First launch: nothing exists yet, so writing stays allowed.
            if (primary.IsMissing && backup.IsMissing && !temporary.IsUnreadable)
                return null;

            Protect(null);
            _warn("No usable settings copy. Using defaults in memory; existing files will not be overwritten.");
            return null;
        }
    }

    internal void Queue(string json)
    {
        lock (_queueGate)
        {
            if (_closed)
                return;
            _pending = json;
            if (_writer is null)
            {
                _writer = new Thread(WriterLoop) { IsBackground = true, Name = "WorkChatMini.SettingsWriter" };
                _writer.Start();
            }
            Monitor.PulseAll(_queueGate);
        }
    }

    // True only when nothing is waiting and the newest snapshot reached the settings file.
    internal bool Flush(TimeSpan timeout)
    {
        var clock = Stopwatch.StartNew();
        lock (_queueGate)
        {
            while (_pending is not null || _writing)
            {
                TimeSpan left = timeout - clock.Elapsed;
                if (left <= TimeSpan.Zero)
                    return false;
                Monitor.Wait(_queueGate, left);
            }
            return _lastWriteSucceeded;
        }
    }

    // Drains the pending snapshot, then stops accepting new ones.
    internal void Complete(TimeSpan timeout)
    {
        Thread? writer;
        lock (_queueGate)
        {
            _closed = true;
            writer = _writer;
            Monitor.PulseAll(_queueGate);
        }
        if (writer is not null && writer != Thread.CurrentThread)
            writer.Join(timeout);
    }

    internal void ReportFailure(string message)
    {
        lock (_logGate)
        {
            long now = Environment.TickCount64;
            if (_failureLogged && now - _lastFailureLogTick < RepeatLogIntervalMs)
            {
                _suppressedFailures++;
                return;
            }
            _warn(_suppressedFailures > 0 ? $"{message} | suppressed={_suppressedFailures}" : message);
            _failureLogged = true;
            _lastFailureLogTick = now;
            _suppressedFailures = 0;
        }
    }

    internal static string Describe(Exception ex) => ex is JsonException json
        ? $"JsonException line={json.LineNumber} byte={json.BytePositionInLine}"
        : $"{ex.GetType().Name} (0x{ex.HResult:X8})";

    private void ReportSuccess()
    {
        lock (_logGate)
        {
            if (!_failureLogged)
                return;
            _warn($"Settings saving works again | suppressed={_suppressedFailures}");
            _failureLogged = false;
            _suppressedFailures = 0;
        }
    }

    private void WriterLoop()
    {
        while (true)
        {
            string json;
            lock (_queueGate)
            {
                while (_pending is null && !_closed)
                    Monitor.Wait(_queueGate);
                if (_pending is null)
                    return;
                json = _pending;
                _pending = null;
                _writing = true;
            }

            bool saved = false;
            var clock = Stopwatch.StartNew();
            try
            {
                saved = Persist(json);
            }
            catch (Exception ex)
            {
                // Background persistence must never destabilize the app.
                ReportFailure($"Settings save failed: {Describe(ex)}");
            }
            finally
            {
                lock (_queueGate)
                {
                    _writing = false;
                    _lastWriteSucceeded = saved;
                    Monitor.PulseAll(_queueGate);
                }
                // Failures are already reported (throttled); their retry delay is not a slow disk.
                if (saved && clock.Elapsed.TotalMilliseconds >= 120)
                {
                    SlowWriteReports++;
                    AppLogger.Warn("PERF", $"Slow settings write | elapsedMs={clock.Elapsed.TotalMilliseconds:0} | backgroundThread=true");
                }
            }
        }
    }

    private bool Persist(string json)
    {
        if (!_isUsable(json))
        {
            ReportFailure("Settings save rejected: snapshot is not usable.");
            return false;
        }

        byte[] bytes = Utf8.GetBytes(json);
        lock (_fileGate)
        {
            if (_protected && !TryResume())
            {
                ReportFailure("Settings not saved: existing files are protected after a failed load.");
                return false;
            }

            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                    GuardExistingFile();
                    WriteDurable(_path, bytes);
                    break;
                }
                catch (Exception ex)
                {
                    if (attempt >= RetryDelaysMs.Length)
                    {
                        ReportFailure($"Settings save failed: {Describe(ex)}");
                        return false;
                    }
                    Thread.Sleep(RetryDelaysMs[attempt]);
                }
            }

            try
            {
                WriteDurable(BackupPath, bytes);
                ReportSuccess();
            }
            catch (Exception ex)
            {
                ReportFailure($"Settings saved, but the backup was not updated: {Describe(ex)}");
            }
            return true;
        }
    }

    // The file may have changed since it was loaded: never replace something that cannot be
    // read, and keep a copy of anything damaged before replacing it.
    private void GuardExistingFile()
    {
        byte[] existing;
        try { existing = File.ReadAllBytes(_path); }
        catch (FileNotFoundException) { return; }
        if (!_isUsable(Decode(existing)) && !Preserve(existing))
            throw new IOException("Damaged settings could not be preserved.");
    }

    private void Protect(byte[]? resumeOnlyIfFileEquals)
    {
        _protected = true;
        _resumeOnlyIfFileEquals = resumeOnlyIfFileEquals;
    }

    private bool TryResume()
    {
        if (_resumeOnlyIfFileEquals is null)
            return false;
        try
        {
            if (!File.ReadAllBytes(_path).AsSpan().SequenceEqual(_resumeOnlyIfFileEquals))
                return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        _protected = false;
        _resumeOnlyIfFileEquals = null;
        _warn("Settings file is readable and unchanged; saving resumed.");
        return true;
    }

    // Content-addressed name: repeated launches do not pile up copies of the same damage.
    private bool Preserve(byte[] bytes)
    {
        string copy = _path + ".corrupt-" + Convert.ToHexString(SHA256.HashData(bytes), 0, 6).ToLowerInvariant();
        try
        {
            if (File.Exists(copy) && File.ReadAllBytes(copy).AsSpan().SequenceEqual(bytes))
                return true;
            WriteDurable(copy, bytes);
            _warn($"Damaged settings preserved as {Path.GetFileName(copy)}.");
            return true;
        }
        catch (Exception ex)
        {
            _warn($"Damaged settings could not be copied: {Describe(ex)}");
            return false;
        }
    }

    private void SyncBackup(byte[] bytes)
    {
        try
        {
            FileSnapshot current = Read(BackupPath);
            if (current.Bytes is null || !current.Bytes.AsSpan().SequenceEqual(bytes))
                WriteDurable(BackupPath, bytes);
        }
        catch (Exception ex)
        {
            _warn($"Settings backup was not updated: {Describe(ex)}");
        }
    }

    // Same-directory temporary file, flushed to disk, then renamed over the target.
    private static void WriteDurable(string path, byte[] bytes)
    {
        string temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temporary, path, overwrite: true);
    }

    private static string Decode(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), Utf8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    // File.Exists also returns false on access errors, so absence is decided by the read itself.
    private static FileSnapshot Read(string path)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return new FileSnapshot(File.ReadAllBytes(path), null);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return default;
            }
            catch (Exception ex)
            {
                if (attempt >= RetryDelaysMs.Length)
                    return new FileSnapshot(null, ex);
                Thread.Sleep(RetryDelaysMs[attempt]);
            }
        }
    }

    private T? Parse<T>(FileSnapshot file, Func<string, T> parse, string label) where T : class
    {
        if (file.Error is not null)
        {
            _warn($"Cannot read {label}: {Describe(file.Error)}");
            return null;
        }
        if (file.Bytes is null)
            return null;
        try
        {
            return parse(Decode(file.Bytes));
        }
        catch (Exception ex)
        {
            _warn($"Unusable {label}: {Describe(ex)}");
            return null;
        }
    }

    private readonly record struct FileSnapshot(byte[]? Bytes, Exception? Error)
    {
        internal bool IsMissing => Bytes is null && Error is null;
        internal bool IsUnreadable => Error is not null;
    }
}
