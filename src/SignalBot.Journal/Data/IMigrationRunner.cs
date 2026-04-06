namespace SignalBot.Journal.Data;

public interface IMigrationRunner
{
    Task RunAsync(CancellationToken ct = default);
}
