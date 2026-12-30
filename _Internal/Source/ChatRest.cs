namespace WorkChatMini;

// When a chat app that nobody uses is closed, when it is looked at again, and what a look found out.
internal sealed class ChatRest
{
    internal static readonly TimeSpan CloseAfter = TimeSpan.FromMinutes(10), CheckEvery = TimeSpan.FromMinutes(10);
    // A page first shows no count while it loads; on a busy PC the count came after most of a minute.
    internal static readonly TimeSpan NoCountMeansNone = TimeSpan.FromSeconds(50), CountSettles = TimeSpan.FromSeconds(8),
        GiveUp = TimeSpan.FromSeconds(100);

    // The page's whole unread count when it was last seen.
    internal int Known { get; private set; }
    internal DateTimeOffset CheckedAt { get; set; }

    internal ChatRest(int known, DateTimeOffset now) => (Known, CheckedAt) = (known, now);

    internal bool IsDue(DateTimeOffset now) => now - CheckedAt >= CheckEvery;

    // One look without any count, after there was one, may be a page that had not loaded its count yet.
    internal bool Unsure { get; private set; }

    // How many arrived since the last look. A lower count means that some were read elsewhere.
    internal int Arrived(int count)
    {
        if (count == 0 && Known > 0 && !Unsure)
        {
            Unsure = true;
            return 0;
        }
        // Fewer than before the doubtful look: that look was right, and these are all new.
        int arrived = Unsure && count < Known ? count : Math.Max(0, count - Known);
        Unsure = false;
        Known = count;
        return arrived;
    }

    // Watches one loading page: null while it is too early to tell.
    internal sealed class Reading
    {
        private readonly DateTimeOffset _start;
        private DateTimeOffset _since;
        private DateTimeOffset? _goneSince;
        private int _count;

        internal Reading(DateTimeOffset now) => _start = _since = now;

        internal int? Take(int count, DateTimeOffset now)
        {
            // "Anna sent a message" blinks in place of the count, so a short gap changes nothing.
            if (count == 0 && _count > 0)
            {
                _goneSince ??= now;
                if (now - _goneSince < CountSettles)
                    return null;
            }
            else
                _goneSince = null;
            if (count != _count)
                (_count, _since) = (count, now);
            TimeSpan steady = now - _since;
            return _count > 0 ? steady >= CountSettles ? _count : null
                : steady >= NoCountMeansNone && now - _start >= NoCountMeansNone ? 0 : null;
        }
    }
}
