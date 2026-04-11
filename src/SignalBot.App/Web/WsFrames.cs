using System.Collections.Generic;
using SignalBot.Core.Channels;

namespace SignalBot.App.Web;

/// <summary>
/// Concrete WsMessage frames serialized to the dashboard (08 §4). Each is written
/// with an explicit "type" discriminator by the WebSocketHub. SignalWsMessage is
/// the frame the SignalEngine's wsSignalFactory produces (must-deliver).
/// </summary>
public sealed record HelloWsMessage(long Seq, string ServerTimeUtc, IReadOnlyList<string> Symbols) : WsMessage(Seq);

public sealed record QuoteWsMessage(long Seq, string Symbol, decimal Bid, decimal Ask, decimal Last, string FeedTimeUtc) : WsMessage(Seq);

public sealed record SignalWsMessage(long Seq, SignalDto Signal) : WsMessage(Seq);
