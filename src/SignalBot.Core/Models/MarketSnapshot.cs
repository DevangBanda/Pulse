using SignalBot.Core.Enums;

namespace SignalBot.Core.Models;

public sealed record MarketSnapshot
{
    public Guid Id { get; init; }
    public Guid SignalId { get; init; }
    public string Symbol { get; init; } = "";
    public SnapshotType SnapshotType { get; init; }
    public string JsonPayload { get; init; } = "";
    public DateTime FeedTimeUtc { get; init; }
    public DateTime CreatedAtUtc { get; init; }
}
