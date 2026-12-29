using System.Globalization;

namespace WorkChatMini;

// Reads the unread count a chat page puts in its title, "(2) Messenger", and tells when it rose.
// Titles are only compared here; they are never logged or stored.
internal sealed class UnreadTitleTracker
{
    // A page that just loaded shows messages that were already there. On a busy PC the first count
    // can take a minute to appear, and it may still climb for a moment after that.
    internal static readonly TimeSpan FirstCountLimit = TimeSpan.FromMinutes(2);
    internal static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(15);
    // The count must be gone for this long to be believed. Pages blink their title, and a hidden
    // page's timers may run only once a minute, so an alert nobody has looked at waits longer.
    internal static readonly TimeSpan ClearTime = TimeSpan.FromSeconds(4);
    internal static readonly TimeSpan ClearTimeAfterAlert = TimeSpan.FromSeconds(90);

    private readonly string[] _pageNames;
    private int _known;
    // The part of the count that was there when the app was last looked at.
    private int _seen;
    private bool _alertPending;
    private DateTimeOffset? _clearSince;
    private DateTimeOffset _settleUntil = DateTimeOffset.MaxValue;
    private bool _counted;

    internal UnreadTitleTracker(params string[] pageNames) => _pageNames = pageNames;

    internal void PageLoaded(DateTimeOffset now)
    {
        _known = 0;
        _seen = 0;
        _alertPending = false;
        _clearSince = null;
        _settleUntil = now + FirstCountLimit;
        _counted = false;
    }

    internal void MarkAlerted() => _alertPending = true;

    internal void MarkSeen()
    {
        _alertPending = false;
        _seen = _known;
    }

    // How many arrived since the app was last looked at; 0 once the page shows no count for a while.
    internal int NewCount(DateTimeOffset now) =>
        _clearSince is { } since && now - since >= ClearTimeAfterAlert ? 0 : Math.Max(0, _known - _seen);

    // Everything unread, new or not.
    internal int Count(DateTimeOffset now) => _clearSince is { } since && now - since >= ClearTimeAfterAlert ? 0 : _known;

    // The new count when it rose, otherwise 0.
    internal int Observe(string? title, DateTimeOffset now)
    {
        if (!TryReadCount(title, out int count))
        {
            // "Anna sent a message" is the page blinking, not proof that everything was read.
            if (title is not null && _pageNames.Any(name => title.Contains(name, StringComparison.OrdinalIgnoreCase)))
                _clearSince ??= now;
            return 0;
        }

        if (_clearSince is { } since && now - since >= (_alertPending ? ClearTimeAfterAlert : ClearTime))
            _known = _seen = 0;
        _clearSince = null;
        bool rose = count > _known;
        _known = count;
        if (!_counted)
        {
            _counted = true;
            if (now < _settleUntil && now + SettleTime < _settleUntil)
                _settleUntil = now + SettleTime;
        }
        // Messages that were already there when the page loaded are not new; a lower count means some were read.
        _seen = now < _settleUntil ? count : Math.Min(_seen, count);
        return rose && now >= _settleUntil ? count : 0;
    }

    // "(3) Discord", "(99+) Messenger". "(0)" and "(draft)" are not counts.
    internal static bool TryReadCount(string? title, out int count)
    {
        count = 0;
        ReadOnlySpan<char> text = title.AsSpan().TrimStart();
        if (text.IsEmpty || text[0] != '(')
            return false;
        int close = text.IndexOf(')');
        return close > 1 &&
            int.TryParse(text[1..close].TrimEnd('+'), NumberStyles.None, CultureInfo.InvariantCulture, out count) &&
            count > 0;
    }
}
