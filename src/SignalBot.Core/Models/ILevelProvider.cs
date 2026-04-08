namespace SignalBot.Core.Models;

public interface ILevelProvider
{
    Task<IReadOnlyList<OptionsLevel>> GetActiveLevelsAsync(CancellationToken ct);
}
