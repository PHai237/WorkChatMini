using System.Runtime.InteropServices;

namespace WorkChatMini;

// The one system-wide key: it stops WorkChat to give its RAM back, and opens it again.
// Shared by the running app and by the small process that waits while WorkChat is stopped.
internal sealed record HotKeyChoice(string Id, string Label, uint Modifiers, uint Key);

internal static class GlobalHotKey
{
    internal const int Id = 0x4D43; // "MC"
    internal const int WmHotKey = 0x0312;
    internal const string OffId = "Off";
    internal const string DefaultId = "AltEsc";

    // The previous owner of the key (the app, or the waiting process) may still be closing.
    internal const int PreferredAttempts = 8;
    internal static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(400);

    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    // Holding the keys counts as one press: without it, auto-repeat toggles over and over.
    internal const uint ModNoRepeat = 0x4000;

    internal static readonly IReadOnlyList<HotKeyChoice> Choices = new HotKeyChoice[]
    {
        new(DefaultId, "Alt + Esc", ModAlt, 0x1B),
        new("AltBacktick", "Alt + `", ModAlt, 0xC0),
        new("CtrlAltQ", "Ctrl + Alt + Q", ModControl | ModAlt, 0x51)
    };

    internal static string Normalize(string? id) =>
        id == OffId || Choices.Any(choice => choice.Id == id) ? id! : DefaultId;

    // Null when the user turned the key off.
    internal static HotKeyChoice? Find(string? id)
    {
        string wanted = Normalize(id);
        return Choices.FirstOrDefault(choice => choice.Id == wanted);
    }

    // The chosen key first. Another one only when Windows or another program keeps the chosen
    // key for good, so WorkChat never stays without a way back.
    internal static IEnumerable<HotKeyChoice> Candidates(string? id, bool allowFallback)
    {
        if (Find(id) is not { } preferred)
            return Array.Empty<HotKeyChoice>();
        return allowFallback
            ? Choices.Where(choice => choice.Id != preferred.Id).Prepend(preferred)
            : new[] { preferred };
    }

    internal static HotKeyChoice? TryRegister(IntPtr hwnd, string? id, bool allowFallback) =>
        Candidates(id, allowFallback).FirstOrDefault(choice =>
            RegisterHotKey(hwnd, Id, choice.Modifiers | ModNoRepeat, choice.Key));

    internal static void Unregister(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero)
            UnregisterHotKey(hwnd, Id);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
