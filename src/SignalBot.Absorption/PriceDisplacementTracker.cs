using SignalBot.Core.Enums;
using SignalBot.Core.Models;

namespace SignalBot.Absorption;

/// <summary>
/// Causal, direction-aware displacement tracker (03 §3). From a window-start
/// reference price, tracks the max move in the tested aggressors' reward direction
/// ("favorable" — small ⇒ absorption) and the max move toward the prospective
/// signal ("adverse"), in integer ticks, using only prices observed so far.
///
/// The <c>context</c> is the prospective SIGNAL direction:
///   Short signal  ⇒ faded buyers  ⇒ favorable = UP   (last - reference)
///   Long  signal  ⇒ faded sellers ⇒ favorable = DOWN (reference - last)
/// Do NOT invert favorable to the signal's own direction (that breaks the detector).
/// Owned by the processing thread; not thread-safe by design.
/// </summary>
public sealed class PriceDisplacementTracker
{
    private int _refTicks;
    private SignalDirection _context;
    private int _maxFavorable;
    private int _maxAdverse;

    public void Reset(Px reference, SignalDirection context, DateTime now)
    {
        _refTicks = reference.Ticks;
        _context = context;
        _maxFavorable = 0;
        _maxAdverse = 0;
        // `now` is part of the contract (window-start instant); extremes are time-independent
        // beyond being computed only from subsequently-observed prices (causality).
    }

    public void Observe(Px last, DateTime now)
    {
        int up = last.Ticks - _refTicks;   // >0 means price moved up
        int down = _refTicks - last.Ticks; // >0 means price moved down

        // Short signal: favorable = up; adverse = down.
        // Long  signal: favorable = down; adverse = up.
        int favorable = _context == SignalDirection.Short ? up : down;
        int adverse   = _context == SignalDirection.Short ? down : up;

        if (favorable > _maxFavorable) _maxFavorable = favorable;
        if (adverse > _maxAdverse) _maxAdverse = adverse;
    }

    public int MaxFavorableMoveTicks => _maxFavorable;
    public int MaxAdverseMoveTicks => _maxAdverse;
}
