using FluentAssertions;
using SignalBot.Absorption;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using SignalBot.UnitTests.TestSupport;
using Xunit;

namespace SignalBot.UnitTests.Absorption;

public sealed class PriceDisplacementTrackerTests
{
    // Short context (resistance, buyers faded): favorable = UP move.
    [Fact]
    public void Short_context_favorable_tracks_up_move()
    {
        var t = new PriceDisplacementTracker();
        var refPx = new Px(100);
        t.Reset(refPx, SignalDirection.Short, Ev.T(0));

        t.Observe(new Px(102), Ev.T(1));  // up 2  (favorable for faded buyers)
        t.Observe(new Px(99),  Ev.T(2));  // down 1 (adverse: toward short signal)
        t.Observe(new Px(101), Ev.T(3));  // up 1

        t.MaxFavorableMoveTicks.Should().Be(2);  // best up = 2
        t.MaxAdverseMoveTicks.Should().Be(1);    // best down = 1
    }

    // Long context (support, sellers faded): favorable = DOWN move.
    [Fact]
    public void Long_context_favorable_tracks_down_move()
    {
        var t = new PriceDisplacementTracker();
        var refPx = new Px(100);
        t.Reset(refPx, SignalDirection.Long, Ev.T(0));

        t.Observe(new Px(97),  Ev.T(1));  // down 3 (favorable for faded sellers)
        t.Observe(new Px(103), Ev.T(2));  // up 3   (adverse: toward long signal)
        t.Observe(new Px(99),  Ev.T(3));  // down 1

        t.MaxFavorableMoveTicks.Should().Be(3);  // best down = 3
        t.MaxAdverseMoveTicks.Should().Be(3);    // best up = 3
    }

    [Fact]
    public void No_move_yields_zero_favorable_and_adverse()
    {
        var t = new PriceDisplacementTracker();
        t.Reset(new Px(100), SignalDirection.Short, Ev.T(0));
        t.Observe(new Px(100), Ev.T(1));
        t.MaxFavorableMoveTicks.Should().Be(0);
        t.MaxAdverseMoveTicks.Should().Be(0);
    }

    [Fact]
    public void Reset_clears_prior_extremes_and_rebaselines()
    {
        var t = new PriceDisplacementTracker();
        t.Reset(new Px(100), SignalDirection.Short, Ev.T(0));
        t.Observe(new Px(110), Ev.T(1));   // up 10
        t.MaxFavorableMoveTicks.Should().Be(10);

        t.Reset(new Px(200), SignalDirection.Short, Ev.T(2));
        t.Observe(new Px(201), Ev.T(3));   // up 1 from NEW reference
        t.MaxFavorableMoveTicks.Should().Be(1);
        t.MaxAdverseMoveTicks.Should().Be(0);
    }
}
