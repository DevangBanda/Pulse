using FluentAssertions;
using SignalBot.Signals;
using Xunit;

namespace SignalBot.UnitTests.Signals;

public class DailyCapFilterTests
{
    private const string Tz = "America/New_York";

    // 2026-06-28 14:00 UTC = 10:00 ET (EDT, UTC-4) → ET date 2026-06-28
    private static readonly DateTime Day1Morning = new(2026, 6, 28, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Allows_up_to_cap_then_blocks()
    {
        var sut = new DailyCapFilter();
        for (int i = 0; i < 10; i++)
            sut.Allow("ES", Day1Morning.AddSeconds(i), 10, Tz).Should().BeTrue($"signal {i} within cap");
        sut.Allow("ES", Day1Morning.AddSeconds(11), 10, Tz).Should().BeFalse("11th exceeds cap of 10");
    }

    [Fact]
    public void Cap_is_per_symbol()
    {
        var sut = new DailyCapFilter();
        for (int i = 0; i < 10; i++) sut.Allow("ES", Day1Morning, 10, Tz);
        sut.Allow("NQ", Day1Morning, 10, Tz).Should().BeTrue("NQ has its own counter");
    }

    [Fact]
    public void Counter_resets_on_new_exchange_day()
    {
        var sut = new DailyCapFilter();
        for (int i = 0; i < 10; i++) sut.Allow("ES", Day1Morning, 10, Tz).Should().BeTrue();
        sut.Allow("ES", Day1Morning, 10, Tz).Should().BeFalse();
        // next ET day
        var day2 = Day1Morning.AddDays(1);
        sut.Allow("ES", day2, 10, Tz).Should().BeTrue("new ET day resets the count");
    }

    [Fact]
    public void Day_boundary_uses_event_time_in_configured_tz_not_utc_date()
    {
        var sut = new DailyCapFilter();
        // 2026-06-28 01:00 UTC = 2026-06-27 21:00 ET → ET date is the 27th.
        var lateNightUtc = new DateTime(2026, 6, 28, 1, 0, 0, DateTimeKind.Utc);
        // 2026-06-28 14:00 UTC = 2026-06-28 10:00 ET → ET date is the 28th.
        var nextMorningUtc = new DateTime(2026, 6, 28, 14, 0, 0, DateTimeKind.Utc);

        for (int i = 0; i < 10; i++) sut.Allow("ES", lateNightUtc, 10, Tz).Should().BeTrue();
        sut.Allow("ES", lateNightUtc, 10, Tz).Should().BeFalse("cap reached on ET 27th");
        // Same UTC day, but a different ET day → fresh count.
        sut.Allow("ES", nextMorningUtc, 10, Tz).Should().BeTrue("ET 28th is a separate session day");
    }
}
