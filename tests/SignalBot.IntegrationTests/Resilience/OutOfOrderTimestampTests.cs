// tests/SignalBot.IntegrationTests/Resilience/OutOfOrderTimestampTests.cs
// Task 6 — out-of-order timestamps: monotonic clamp + no crash (07 §8, 02 §4 rule 2).
using FluentAssertions;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.Core.Time;
using Xunit;

namespace SignalBot.IntegrationTests.Resilience;

public sealed class OutOfOrderTimestampTests
{
    [Fact]
    public void Clock_never_goes_backwards_on_an_out_of_order_event()
    {
        var clock = new EventDrivenClock();
        var t = new DateTime(2026, 6, 26, 14, 30, 0, DateTimeKind.Utc);

        clock.Advance(t);
        var afterForward = clock.UtcNow;

        clock.Advance(t.AddSeconds(-5)); // backwards feed timestamp
        var afterBackward = clock.UtcNow;

        afterBackward.Should().Be(afterForward, "Advance clamps non-decreasing (02 §4 rule 2)");
        afterBackward.Should().BeOnOrAfter(t);
    }

    [Fact]
    public void Feeding_out_of_order_events_through_the_engine_does_not_crash()
    {
        var level = Make.Level("ES", 6425.00m);
        var harness = FailureTestHarness.Build(new[] { level });
        var t0 = Make.Base0;

        var events = new List<MarketDataEvent>
        {
            Make.Quote("ES", 6424.75m, 200, 6425.00m, 800, t: t0),
            Make.Trade("ES", 6425.00m, 50, AggressorSide.Buy, 6424.75m, 6425.00m, t: t0.AddSeconds(2)),
            // Out-of-order: earlier feed time than the previous event.
            Make.Trade("ES", 6425.00m, 50, AggressorSide.Buy, 6424.75m, 6425.00m, t: t0.AddSeconds(-3)),
            Make.Trade("ES", 6425.00m, 50, AggressorSide.Buy, 6424.75m, 6425.00m, t: t0.AddSeconds(3)),
        };

        var act = () => harness.Feed(events);

        act.Should().NotThrow("out-of-order timestamps are clamped, not fatal (07 §8)");
        harness.Clock.UtcNow.Should().Be(t0.AddSeconds(3), "clock holds at the max feed time seen");
    }
}
