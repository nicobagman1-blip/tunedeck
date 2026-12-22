namespace TuneDeck.Core.Tests.Fakes;

/// <summary>A clock the test sets; local time is UTC so day folders are predictable.</summary>
public sealed class ManualTime(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow() => Now;
}
