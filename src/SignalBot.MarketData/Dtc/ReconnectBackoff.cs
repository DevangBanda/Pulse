#pragma warning disable RS0030 // Seeded Random is deterministic and required for test reproducibility; unseeded Random would be banned.
using System;

namespace SignalBot.MarketData.Dtc;

/// <summary>
/// Pure exponential-backoff-with-jitter sequence generator: base, base*2,
/// base*4 ... capped at max, each scaled by a random factor in
/// [1 - jitterFraction, 1 + jitterFraction]. Uses a SEEDED Random so the
/// sequence is reproducible in tests (unseeded Random is banned).
/// </summary>
public sealed class ReconnectBackoff
{
    private readonly double _baseSeconds;
    private readonly double _maxSeconds;
    private readonly double _jitterFraction;
    private readonly Random _random;
    private int _attempt;

    public ReconnectBackoff(TimeSpan baseDelay, TimeSpan maxDelay, double jitterFraction, int seed)
    {
        if (baseDelay <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(baseDelay));
        if (maxDelay < baseDelay) throw new ArgumentOutOfRangeException(nameof(maxDelay));
        if (jitterFraction is < 0.0 or > 1.0) throw new ArgumentOutOfRangeException(nameof(jitterFraction));

        _baseSeconds = baseDelay.TotalSeconds;
        _maxSeconds = maxDelay.TotalSeconds;
        _jitterFraction = jitterFraction;
        _random = new Random(seed);
        _attempt = 0;
    }

    /// <summary>Next backoff delay; advances the internal attempt counter.</summary>
    public TimeSpan NextDelay()
    {
        // Uncapped exponential: base * 2^attempt, guarded against overflow.
        var uncapped = _attempt >= 30
            ? _maxSeconds
            : _baseSeconds * Math.Pow(2, _attempt);
        var capped = Math.Min(uncapped, _maxSeconds);
        _attempt++;

        if (_jitterFraction == 0.0)
            return TimeSpan.FromSeconds(capped);

        // factor in [1 - jitter, 1 + jitter]
        var factor = 1.0 + ((_random.NextDouble() * 2.0 - 1.0) * _jitterFraction);
        return TimeSpan.FromSeconds(capped * factor);
    }

    /// <summary>Reset to the first attempt after a successful connection.</summary>
    public void Reset() => _attempt = 0;
}
#pragma warning restore RS0030
