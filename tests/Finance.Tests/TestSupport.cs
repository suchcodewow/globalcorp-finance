namespace Globalcorp.Finance.Tests;

/// <summary>A clock frozen at a fixed date, so generated data is fully deterministic in tests.</summary>
public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public static readonly DateTimeOffset Default = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);

    public FixedTimeProvider() : this(Default) { }

    public override DateTimeOffset GetUtcNow() => now;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}
