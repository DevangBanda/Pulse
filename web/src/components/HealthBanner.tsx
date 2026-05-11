import type { FeedHealthState } from "../lib/types";

interface Props {
  states: Record<string, FeedHealthState>;
}

const ORDER: FeedHealthState[] = ["Connected", "Degraded", "Stale", "Disconnected"];

export function worstState(states: Record<string, FeedHealthState>): FeedHealthState {
  let worst: FeedHealthState = "Connected";
  for (const s of Object.values(states)) {
    if (ORDER.indexOf(s) > ORDER.indexOf(worst)) worst = s;
  }
  return worst;
}

// Mirrors the suppression matrix (06 §2): the user must always know when signals
// are being suppressed and why.
export function suppressionNote(state: FeedHealthState): string {
  switch (state) {
    case "Connected": return "signals active";
    case "Degraded": return "signals suppressed for this symbol (degraded)";
    case "Stale": return "signals suppressed (stale feed)";
    case "Disconnected": return "signals suppressed — reconnecting…";
  }
}

const BG: Record<FeedHealthState, string> = {
  Connected: "#dcfce7",
  Degraded: "#fef9c3",
  Stale: "#fed7aa",
  Disconnected: "#fecaca",
};

export function HealthBanner({ states }: Props) {
  const worst = worstState(states);
  const entries = Object.entries(states);

  return (
    <div
      data-testid="health-banner"
      data-worst={worst}
      style={{
        background: BG[worst],
        borderRadius: 6,
        padding: "6px 12px",
        marginBottom: 12,
        fontSize: 13,
        display: "flex",
        gap: 16,
        flexWrap: "wrap",
      }}
    >
      {entries.length === 0 ? (
        <span>Waiting for feed…</span>
      ) : worst === "Connected" ? (
        <span>All feeds connected — signals active</span>
      ) : (
        entries.map(([symbol, state]) => (
          <span key={symbol}>
            <strong>{symbol}</strong>: {state} — {suppressionNote(state)}
          </span>
        ))
      )}
    </div>
  );
}

export default HealthBanner;
