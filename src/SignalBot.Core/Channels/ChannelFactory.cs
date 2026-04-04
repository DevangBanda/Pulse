using System.Threading.Channels;
using SignalBot.Core.Models;

namespace SignalBot.Core.Channels;

/// <summary>
/// Bounded-channel factory with capacities and full-mode policies from 02 §2.
/// Input/journal use Wait; alert drops newest (DropWrite); ws drops oldest (DropOldest).
/// </summary>
public static class ChannelFactory
{
    public const int InputCapacity = 65_536;
    public const int JournalCapacity = 16_384;
    public const int AlertCapacity = 256;
    public const int WsCapacity = 1_024;

    public static Channel<MarketDataEvent> CreateInput() =>
        Channel.CreateBounded<MarketDataEvent>(new BoundedChannelOptions(InputCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = true
        });

    public static Channel<JournalMsg> CreateJournal() =>
        Channel.CreateBounded<JournalMsg>(new BoundedChannelOptions(JournalCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = true
        });

    public static Channel<AlertMessage> CreateAlert() =>
        Channel.CreateBounded<AlertMessage>(new BoundedChannelOptions(AlertCapacity)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
            SingleWriter = true
        });

    public static Channel<WsMessage> CreateWs() =>
        Channel.CreateBounded<WsMessage>(new BoundedChannelOptions(WsCapacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = true
        });
}
