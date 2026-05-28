using System;
using System.Collections.Generic;
using FluentAssertions;
using SignalBot.App.Tui;
using SignalBot.Core.Enums;
using Spectre.Console.Testing;
using Xunit;

namespace SignalBot.UnitTests.Tui;

public sealed class TuiRendererTests
{
    private static UiSnapshot Snap() => new()
    {
        Symbol = "ES",
        BestBidPrice = 6400.00m,
        BestBidSize = 12,
        BestAskPrice = 6400.25m,
        BestAskSize = 8,
        SpreadTicks = 1,
        Bids = new[] { new DepthRow(6400.00m, 12), new DepthRow(6399.75m, 40) },
        Asks = new[] { new DepthRow(6400.25m, 8), new DepthRow(6400.50m, 25) },
        RecentTrades = new[] { new TradeRow(new DateTime(2026, 7, 8, 14, 30, 1, DateTimeKind.Utc), 6400.25m, 3, AggressorSide.Buy) },
        EventsPerSec = 42,
        Health = FeedHealthState.Connected,
    };

    private static string RenderToText(UiSnapshot s, IReadOnlyList<SignalRow> signals)
    {
        var console = new TestConsole();
        console.Profile.Width = 120;
        console.Write(new TuiRenderer().Render(s, signals));
        return console.Output;
    }

    [Fact]
    public void Renders_symbol_prices_and_health()
    {
        var text = RenderToText(Snap(), Array.Empty<SignalRow>());

        text.Should().Contain("ES");
        text.Should().Contain("6400.00");
        text.Should().Contain("6400.25");
        text.Should().Contain("CONNECTED");
    }

    [Fact]
    public void Renders_recent_trade_and_signal_text()
    {
        var signals = new[]
        {
            new SignalRow(new DateTime(2026, 7, 8, 14, 30, 2, DateTimeKind.Utc), "ES",
                SignalDirection.Short, "ES SHORT WATCH — 6425.00 / score 8.2"),
        };

        var text = RenderToText(Snap(), signals);

        text.Should().Contain("6425.00");
        text.Should().Contain("SHORT WATCH");
    }

    [Fact]
    public void Empty_book_does_not_throw()
    {
        var empty = new UiSnapshot { Symbol = "ES", Health = FeedHealthState.Disconnected };
        var act = () => RenderToText(empty, Array.Empty<SignalRow>());
        act.Should().NotThrow();
    }
}
