using FluentAssertions;
using SignalBot.Absorption;
using SignalBot.Core.Config;
using SignalBot.Core.Enums;
using SignalBot.Core.Models;
using Xunit;

namespace SignalBot.UnitTests.Absorption;

public sealed class AbsorptionEngineTests
{
    private static AbsorptionConfig Absorb() => new()
    {
        WindowMs = 5000,
        ContextWindowMs = 30000,
        MaxRewardTicks = 4,
        MinAggressiveVolume = new Dictionary<string, int> { ["ES"] = 500 },
        LargeTradeThreshold = new Dictionary<string, int> { ["ES"] = 50 }
    };

    private static LiquidityConfig Liq() => new() { MinLiquidityScore = 6.0 };

    private static OptionsLevel Resistance(decimal price = 6400.00m) => new()
    {
        Id = Guid.NewGuid(), TradeSymbol = "ES", LevelPrice = price,
        LevelType = "CALL_WALL", Bias = LevelBias.Resistance, Strength = 8
    };

    [Fact]
    public void BuyersNotRewarded_fires_when_aggression_high_reward_low_liquidity_strong()
    {
        var d = new BuyersNotRewardedDetector(Absorb(), Liq());
        var inputs = new DetectorInputs(
            Symbol: "ES", DistanceToLevelTicks: 1,
            AggBuyVolume5s: 800, AggSellVolume5s: 50,
            MaxFavorableMoveTicks: 2, LiquidityScore: 7.5);

        d.Fires(Resistance(), inputs, maxDistanceTicks: 8).Should().BeTrue();
    }

    [Fact]
    public void BuyersNotRewarded_does_not_fire_when_buyers_rewarded_price_moved()
    {
        var d = new BuyersNotRewardedDetector(Absorb(), Liq());
        var inputs = new DetectorInputs(
            Symbol: "ES", DistanceToLevelTicks: 1,
            AggBuyVolume5s: 800, AggSellVolume5s: 50,
            MaxFavorableMoveTicks: 6,   // > MaxRewardTicks(4) -> buyers WERE rewarded
            LiquidityScore: 7.5);

        d.Fires(Resistance(), inputs, maxDistanceTicks: 8).Should().BeFalse();
    }

    [Fact]
    public void BuyersNotRewarded_does_not_fire_below_min_aggressive_volume()
    {
        var d = new BuyersNotRewardedDetector(Absorb(), Liq());
        var inputs = new DetectorInputs("ES", 1, AggBuyVolume5s: 300, AggSellVolume5s: 10,
            MaxFavorableMoveTicks: 1, LiquidityScore: 9.0);
        d.Fires(Resistance(), inputs, 8).Should().BeFalse();
    }

    [Fact]
    public void BuyersNotRewarded_does_not_fire_when_too_far_from_level()
    {
        var d = new BuyersNotRewardedDetector(Absorb(), Liq());
        var inputs = new DetectorInputs("ES", DistanceToLevelTicks: 12,
            AggBuyVolume5s: 800, AggSellVolume5s: 0, MaxFavorableMoveTicks: 1, LiquidityScore: 9.0);
        d.Fires(Resistance(), inputs, maxDistanceTicks: 8).Should().BeFalse();
    }

    [Fact]
    public void BuyersNotRewarded_does_not_fire_when_liquidity_weak()
    {
        var d = new BuyersNotRewardedDetector(Absorb(), Liq());
        var inputs = new DetectorInputs("ES", 1, 800, 0, MaxFavorableMoveTicks: 1, LiquidityScore: 4.0);
        d.Fires(Resistance(), inputs, 8).Should().BeFalse();
    }

    [Fact]
    public void BuyersNotRewarded_does_not_fire_on_support_level()
    {
        var d = new BuyersNotRewardedDetector(Absorb(), Liq());
        var support = Resistance() with { Bias = LevelBias.Support };
        var inputs = new DetectorInputs("ES", 1, 800, 0, MaxFavorableMoveTicks: 1, LiquidityScore: 9.0);
        d.Fires(support, inputs, 8).Should().BeFalse();
    }

    private static OptionsLevel Support(decimal price = 6380.00m) => new()
    {
        Id = Guid.NewGuid(), TradeSymbol = "ES", LevelPrice = price,
        LevelType = "GAMMA_SUPPORT", Bias = LevelBias.Support, Strength = 7
    };

    [Fact]
    public void SellersNotRewarded_fires_when_sell_aggression_high_reward_low_liquidity_strong()
    {
        var d = new SellersNotRewardedDetector(Absorb(), Liq());
        var inputs = new DetectorInputs("ES", DistanceToLevelTicks: 1,
            AggBuyVolume5s: 30, AggSellVolume5s: 900,
            MaxFavorableMoveTicks: 2, LiquidityScore: 8.0);
        d.Fires(Support(), inputs, 8).Should().BeTrue();
    }

    [Fact]
    public void SellersNotRewarded_does_not_fire_when_sellers_rewarded_price_dropped()
    {
        var d = new SellersNotRewardedDetector(Absorb(), Liq());
        var inputs = new DetectorInputs("ES", 1, AggBuyVolume5s: 0, AggSellVolume5s: 900,
            MaxFavorableMoveTicks: 7,   // > MaxRewardTicks -> sellers WERE rewarded (price fell)
            LiquidityScore: 8.0);
        d.Fires(Support(), inputs, 8).Should().BeFalse();
    }

    [Fact]
    public void SellersNotRewarded_does_not_fire_below_min_sell_volume()
    {
        var d = new SellersNotRewardedDetector(Absorb(), Liq());
        var inputs = new DetectorInputs("ES", 1, 0, AggSellVolume5s: 200, MaxFavorableMoveTicks: 1, LiquidityScore: 9.0);
        d.Fires(Support(), inputs, 8).Should().BeFalse();
    }

    [Fact]
    public void SellersNotRewarded_does_not_fire_on_resistance_level()
    {
        var d = new SellersNotRewardedDetector(Absorb(), Liq());
        var inputs = new DetectorInputs("ES", 1, 0, 900, 1, 9.0);
        d.Fires(Resistance(), inputs, 8).Should().BeFalse();
    }

    // ---- AbsorptionEngine end-to-end tests ----

    private static InstrumentConfig Inst() => new() { Symbol = "ES", TickSize = 0.25m, MaxDistanceTicks = 8 };

    private static (AbsorptionEngine engine, SignalBot.MarketData.OrderBook book, SignalBot.UnitTests.TestSupport.FixedClock clock)
        NewEngine(OptionsLevel level)
    {
        var book = new SignalBot.MarketData.OrderBook(0.25m, 10);
        var clock = new SignalBot.UnitTests.TestSupport.FixedClock();
        var engine = new AbsorptionEngine(book, clock, Absorb(), Liq(), Inst());
        engine.SetActiveLevel(level);
        return (engine, book, clock);
    }

    private static void Advance(SignalBot.UnitTests.TestSupport.FixedClock clock, double sec)
        => clock.UtcNow = SignalBot.UnitTests.TestSupport.Ev.T(sec);

    [Fact]
    public void Engine_emits_BuyersNotRewarded_on_scripted_absorption_at_resistance()
    {
        var level = Resistance(6400.00m);
        var (engine, book, clock) = NewEngine(level);

        // Seed a deep, persistent ask wall at/above the level and a bid just below.
        Advance(clock, 0);
        engine.OnEvent(SignalBot.UnitTests.TestSupport.Ev.Snap(
            bids: new[] { (6399.75m, 200) },
            asks: new[] { (6400.00m, 400), (6400.25m, 400), (6400.50m, 400) }, atSec: 0));

        // Flood aggressive buys into the ask wall; price does NOT move up (stays 6399.75/6400.00).
        var emitted = new List<AbsorptionEvent>();
        for (int k = 0; k < 6; k++)
        {
            double t = 0.1 * (k + 1);
            Advance(clock, t);
            // ask refills each time (reload): re-assert the wall size at the level.
            engine.OnEvent(SignalBot.UnitTests.TestSupport.Ev.L2(DepthSide.Ask, 6400.00m, 400, DepthAction.Update, atSec: t));
            emitted.AddRange(engine.OnEvent(SignalBot.UnitTests.TestSupport.Ev.Trade(
                6400.00m, 150, AggressorSide.Buy, atSec: t, bid: 6399.75m, ask: 6400.00m)));
        }

        emitted.Should().NotBeEmpty();
        var e = emitted[^1];
        e.SetupType.Should().Be(SetupType.BuyersNotRewarded);
        e.Direction.Should().Be(SignalDirection.Short);
        e.AggBuyVolume5s.Should().BeGreaterThanOrEqualTo(500);
        e.MaxFavorableMoveTicks.Should().BeLessThanOrEqualTo(4);
        e.LiquidityScore.Should().BeGreaterThanOrEqualTo(6.0);
        e.Level.Id.Should().Be(level.Id);
        e.FeedTimeUtc.Should().Be(clock.UtcNow);
    }

    [Fact]
    public void Engine_emits_NOTHING_when_buyers_are_rewarded_price_moves_up()
    {
        var level = Resistance(6400.00m);
        var (engine, book, clock) = NewEngine(level);

        Advance(clock, 0);
        engine.OnEvent(SignalBot.UnitTests.TestSupport.Ev.Snap(
            bids: new[] { (6399.75m, 200) },
            asks: new[] { (6400.00m, 100) }, atSec: 0));

        var emitted = new List<AbsorptionEvent>();
        // Aggressive buys, but price marches UP each trade (buyers rewarded): 6400.00 -> 6401.50.
        decimal[] px = { 6400.00m, 6400.50m, 6401.00m, 6401.50m, 6401.75m, 6402.00m };
        for (int k = 0; k < px.Length; k++)
        {
            double t = 0.1 * (k + 1);
            Advance(clock, t);
            emitted.AddRange(engine.OnEvent(SignalBot.UnitTests.TestSupport.Ev.Trade(
                px[k], 150, AggressorSide.Buy, atSec: t, bid: px[k] - 0.25m, ask: px[k])));
        }

        emitted.Should().BeEmpty();   // favorable (up) move exceeds MaxRewardTicks -> no absorption
    }

    [Fact]
    public void Engine_emits_nothing_when_no_active_level()
    {
        var book = new SignalBot.MarketData.OrderBook(0.25m, 10);
        var clock = new SignalBot.UnitTests.TestSupport.FixedClock();
        var engine = new AbsorptionEngine(book, clock, Absorb(), Liq(), Inst());
        engine.SetActiveLevel(null);

        Advance(clock, 1);
        var outp = engine.OnEvent(SignalBot.UnitTests.TestSupport.Ev.Trade(6400m, 1000, AggressorSide.Buy, atSec: 1));
        outp.Should().BeEmpty();
    }
}
