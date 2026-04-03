namespace SignalBot.Core.Time;

public interface IClock
{
    DateTime UtcNow { get; }
}
