import type { SignalDto } from "../lib/types";

// Renders the canonical alert text (04 §7) incl. the trailing
// "Manual confirmation required." and a score badge colored by band (08 §7).
// This card is a read-only viewer; it never sends an order (ADR-0006).
function bandClass(score: number): string {
  if (score >= 8.5) return "score-badge score-aplus";
  if (score >= 7.5) return "score-badge score-valid";
  if (score >= 6.5) return "score-badge score-weak";
  return "score-badge score-watch";
}

export function SignalCard({ signal }: { signal: SignalDto }): JSX.Element {
  const dir = signal.direction.toUpperCase();
  return (
    <div className="signal-card" data-testid="signal-card">
      <div className="signal-card-header">
        <span className="signal-title">
          {signal.symbol} {dir} WATCH — {signal.levelPrice.toFixed(2)}
        </span>
        <span className={bandClass(signal.finalScore)}>
          {signal.finalScore.toFixed(1)} / 10
        </span>
      </div>
      <div className="signal-card-level">
        Level: {signal.levelType} · strength {signal.levelStrength}/10
      </div>
      <div className="signal-card-invalidation">
        Invalidation: {signal.invalidation.toFixed(2)}
      </div>
      <div className="signal-card-disclaimer">Manual confirmation required.</div>
    </div>
  );
}
