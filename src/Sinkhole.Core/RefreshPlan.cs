namespace Sinkhole.Core;

/// <summary>When to ask the Pi-hole again.</summary>
public static class RefreshPlan
{
    /// <summary>No automatic refresh.</summary>
    public const int Off = 0;
    public const int MinSeconds = 5;
    public const int MaxSeconds = 3600;
    public const int DefaultSeconds = 30;

    public static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How often to ask only whether blocking is on, between refreshes. It is one tiny request, and something else (a
    /// Stream Deck button, the web interface) may have just switched it.
    /// </summary>
    public static readonly TimeSpan BlockingCheck = TimeSpan.FromSeconds(5);

    public static int Clamp(int seconds) => seconds <= Off ? Off : Math.Clamp(seconds, MinSeconds, MaxSeconds);

    /// <summary>
    /// The wait before the next automatic refresh, or null to stop until someone steps in. Temporary failures wait
    /// twice as long each time, up to five minutes.
    /// </summary>
    public static TimeSpan? Next(int refreshSeconds, int failuresInARow, PiholeException? failure)
    {
        if (Clamp(refreshSeconds) == Off) return null;
        var normal = TimeSpan.FromSeconds(Clamp(refreshSeconds));
        if (failure is null) return normal;
        if (failure.NeedsAttention) return null;

        var slowed = normal * Math.Pow(2, Math.Clamp(failuresInARow, 1, 10));
        var capped = slowed < LongestWait ? slowed : LongestWait;
        return capped > normal ? capped : normal;
    }
}
