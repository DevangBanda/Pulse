namespace SignalBot.Core.Models;

public readonly record struct Px(int Ticks)
{
    public static Px FromPrice(decimal p, decimal tickSize) =>
        new((int)Math.Round(p / tickSize, MidpointRounding.AwayFromZero));

    public decimal ToPrice(decimal tickSize) => Ticks * tickSize;
}
