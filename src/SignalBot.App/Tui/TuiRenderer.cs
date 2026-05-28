using System;
using System.Collections.Generic;
using System.Globalization;
using Spectre.Console;
using Spectre.Console.Rendering;
using SignalBot.Core.Enums;

namespace SignalBot.App.Tui;

/// <summary>
/// Pure renderer: maps a UiSnapshot + recent signals to a Spectre IRenderable.
/// No I/O, no clock, no statics beyond the invariant culture — fully unit-testable
/// via TestConsole.
/// </summary>
public sealed class TuiRenderer
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private const int BarWidth = 20;

    public IRenderable Render(UiSnapshot s, IReadOnlyList<SignalRow> signals)
    {
        var grid = new Grid();
        grid.AddColumn();
        grid.AddRow(Header(s));
        grid.AddRow(Book(s));
        grid.AddRow(Trades(s));
        grid.AddRow(Signals(signals));
        return grid;
    }

    private static IRenderable Header(UiSnapshot s)
    {
        string bid = s.BestBidPrice?.ToString("F2", Inv) ?? "—";
        string ask = s.BestAskPrice?.ToString("F2", Inv) ?? "—";
        string health = s.Health switch
        {
            FeedHealthState.Connected => "[green]CONNECTED[/]",
            FeedHealthState.Degraded => "[yellow]DEGRADED[/]",
            FeedHealthState.Stale => "[yellow]STALE[/]",
            _ => "[red]DISCONNECTED[/]",
        };
        string text =
            $"[bold]{Markup.Escape(s.Symbol)}[/]   " +
            $"bid [green]{bid}[/] x{s.BestBidSize}    ask [red]{ask}[/] x{s.BestAskSize}    " +
            $"spread {s.SpreadTicks}t    {s.EventsPerSec.ToString("F0", Inv)} ev/s    {health}";
        return new Panel(new Markup(text)) { Header = new PanelHeader("BBO"), Expand = true };
    }

    private static IRenderable Book(UiSnapshot s)
    {
        int max = 1;
        foreach (var r in s.Asks) if (r.Size > max) max = r.Size;
        foreach (var r in s.Bids) if (r.Size > max) max = r.Size;

        var t = new Table { Expand = true, Border = TableBorder.None };
        t.AddColumn("Price");
        t.AddColumn("Size");
        t.AddColumn("Depth");

        // Asks displayed worst (highest) at top → best (lowest) just above the spread.
        for (int i = s.Asks.Count - 1; i >= 0; i--) AddDepthRow(t, s.Asks[i], max, "red");
        for (int i = 0; i < s.Bids.Count; i++) AddDepthRow(t, s.Bids[i], max, "green");

        return new Panel(t) { Header = new PanelHeader("Order Book"), Expand = true };
    }

    private static void AddDepthRow(Table t, DepthRow r, int max, string color)
    {
        int barLen = (int)Math.Round((double)BarWidth * r.Size / max);
        string bar = new string('#', Math.Clamp(barLen, 0, BarWidth));
        t.AddRow(
            new Markup($"[{color}]{r.Price.ToString("F2", Inv)}[/]"),
            new Markup(r.Size.ToString(Inv)),
            new Markup($"[{color}]{bar}[/]"));
    }

    private static IRenderable Trades(UiSnapshot s)
    {
        var t = new Table { Expand = true, Border = TableBorder.None };
        t.AddColumn("Time");
        t.AddColumn("Price");
        t.AddColumn("Size");
        t.AddColumn("Side");
        for (int i = s.RecentTrades.Count - 1; i >= 0; i--) // newest first
        {
            var tr = s.RecentTrades[i];
            string color = tr.Aggressor switch
            {
                AggressorSide.Buy => "green",
                AggressorSide.Sell => "red",
                _ => "grey",
            };
            t.AddRow(
                new Markup(tr.TimeUtc.ToString("HH:mm:ss", Inv)),
                new Markup(tr.Price.ToString("F2", Inv)),
                new Markup(tr.Size.ToString(Inv)),
                new Markup($"[{color}]{tr.Aggressor}[/]"));
        }
        return new Panel(t) { Header = new PanelHeader("Time & Sales"), Expand = true };
    }

    private static IRenderable Signals(IReadOnlyList<SignalRow> signals)
    {
        var t = new Table { Expand = true, Border = TableBorder.None };
        t.AddColumn("Time");
        t.AddColumn("Signal");
        for (int i = signals.Count - 1; i >= 0; i--) // newest first
        {
            var sig = signals[i];
            string color = sig.Direction == SignalDirection.Long ? "green" : "red";
            t.AddRow(
                new Markup(sig.TimeUtc.ToString("HH:mm:ss", Inv)),
                new Markup($"[{color}]{Markup.Escape(sig.Text)}[/]"));
        }
        return new Panel(t) { Header = new PanelHeader("Signals"), Expand = true };
    }
}
