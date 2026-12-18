namespace Sinkhole.Core;

/// <summary>When to ask the Pi-hole again.</summary>
public static class RefreshPlan
{
    public const int MinSeconds = 5;
    public const int MaxSeconds = 3600;
    public const int DefaultSeconds = 30;

    public static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(5);

    public static int Clamp(int seconds) => Math.Clamp(seconds, MinSeconds, MaxSeconds);

    /// <summary>
    /// The wait before the next automatic refresh, or null to stop until someone steps in. Temporary failures wait
    /// twice as long each time, up to five minutes.
    /// </summary>
    public static TimeSpan? Next(int refreshSeconds, int failuresInARow, PiholeException? failure)
    {
        var normal = TimeSpan.FromSeconds(Clamp(refreshSeconds));
        if (failure is null) return normal;
        if (failure.NeedsAttention) return null;

        var slowed = normal * Math.Pow(2, Math.Clamp(failuresInARow, 1, 10));
        var capped = slowed < LongestWait ? slowed : LongestWait;
        return capped > normal ? capped : normal;
    }
}
