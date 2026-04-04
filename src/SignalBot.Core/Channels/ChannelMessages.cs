using SignalBot.Core.Models;

namespace SignalBot.Core.Channels;

public abstract record JournalMsg;

public sealed record SignalJournalMsg(TradingSignal Signal) : JournalMsg;

public sealed record SnapshotJournalMsg(MarketSnapshot Snapshot) : JournalMsg;

public sealed record AlertMessage(TradingSignal Signal);

public abstract record WsMessage(long Seq);
