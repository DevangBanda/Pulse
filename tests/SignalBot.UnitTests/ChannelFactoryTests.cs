using System.Threading.Channels;
using FluentAssertions;
using SignalBot.Core.Channels;
using SignalBot.Core.Models;
using Xunit;

namespace SignalBot.UnitTests;

public sealed class ChannelFactoryTests
{
    [Fact]
    public void Capacities_MatchSpec()
    {
        ChannelFactory.InputCapacity.Should().Be(65_536);
        ChannelFactory.JournalCapacity.Should().Be(16_384);
        ChannelFactory.AlertCapacity.Should().Be(256);
        ChannelFactory.WsCapacity.Should().Be(1_024);
    }

    [Fact]
    public void AlertChannel_DropsNewestWhenFull_NeverBlocks()
    {
        Channel<AlertMessage> ch = ChannelFactory.CreateAlert();
        for (int i = 0; i < ChannelFactory.AlertCapacity; i++)
        {
            ch.Writer.TryWrite(new AlertMessage(new TradingSignal { Symbol = "ES" })).Should().BeTrue();
        }
        ch.Writer.TryWrite(new AlertMessage(new TradingSignal { Symbol = "ES" })).Should().BeTrue();
        int drained = 0;
        while (ch.Reader.TryRead(out _)) drained++;
        drained.Should().Be(ChannelFactory.AlertCapacity);
    }

    [Fact]
    public void WsChannel_DropsOldestWhenFull()
    {
        Channel<WsMessage> ch = ChannelFactory.CreateWs();
        for (int i = 0; i < ChannelFactory.WsCapacity; i++)
        {
            ch.Writer.TryWrite(new TestWsMessage(i)).Should().BeTrue();
        }
        ch.Writer.TryWrite(new TestWsMessage(9999)).Should().BeTrue();
        ch.Reader.TryRead(out var first).Should().BeTrue();
        first!.Seq.Should().Be(1);
    }

    [Fact]
    public void JournalChannel_IsBounded_AtCapacity()
    {
        Channel<JournalMsg> ch = ChannelFactory.CreateJournal();
        int written = 0;
        for (int i = 0; i < ChannelFactory.JournalCapacity; i++)
        {
            if (ch.Writer.TryWrite(new SnapshotJournalMsg(new MarketSnapshot { Symbol = "ES" }))) written++;
        }
        written.Should().Be(ChannelFactory.JournalCapacity);
        ch.Writer.TryWrite(new SnapshotJournalMsg(new MarketSnapshot { Symbol = "ES" })).Should().BeFalse();
    }

    private sealed record TestWsMessage(long Seq) : WsMessage(Seq);
}
