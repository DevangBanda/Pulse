namespace SignalBot.Journal.Rows;

// Dapper materialization target for signal_tags rows.
// Columns mapped explicitly via SQL aliases.
internal sealed class TagRow
{
    public string Id { get; init; } = "";
    public string SignalId { get; init; } = "";
    public string Tag { get; init; } = "";
    public string CreatedAtUtc { get; init; } = "";
}
