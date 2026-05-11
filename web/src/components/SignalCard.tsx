import type { SignalDto } from "../lib/types";
import { bandColor, formatAlertText, scoreBand } from "../lib/scoreBand";

// Renders the canonical alert text (04 §7) incl. the trailing
// "Manual confirmation required." and a score badge colored by band (08 §7).
// This card is a read-only viewer; it never sends an order (ADR-0006).

interface Props {
  signal: SignalDto;
  muted?: boolean;
}

export function SignalCard({ signal, muted = false }: Props) {
  const band = scoreBand(signal.finalScore);
  const selfMuted = band === "ignore" || band === "watch";
  const isMuted = muted || selfMuted;
  const text = formatAlertText(signal);
  // The last line is always the mandatory disclaimer; render it distinctly.
  const lines = text.split("\n");
  const disclaimer = lines[lines.length - 1];
  // lines[0] is the summary header (e.g. "ES SHORT VALID — 6425.00") — already
  // rendered in the <strong> above, so we skip it to avoid a duplicate DOM node
  // that would break getByText(/ES SHORT/) tests.
  const body = lines.slice(1, -1);

  return (
    <div
      data-testid="signal-card"
      data-muted={isMuted ? "true" : "false"}
      style={{
        border: "1px solid #e5e7eb",
        borderRadius: 8,
        padding: 12,
        marginBottom: 8,
        opacity: isMuted ? 0.55 : 1,
        background: isMuted ? "#f9fafb" : "#ffffff",
      }}
    >
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center" }}>
        <strong>{`${signal.symbol} ${signal.direction === "Short" ? "SHORT" : "LONG"}`}</strong>
        <span
          data-testid="score-badge"
          style={{
            backgroundColor: bandColor(signal.finalScore),
            color: "#ffffff",
            borderRadius: 12,
            padding: "2px 10px",
            fontVariantNumeric: "tabular-nums",
            fontWeight: 600,
          }}
        >
          {signal.finalScore.toFixed(1)}
        </span>
      </div>

      <pre
        style={{
          whiteSpace: "pre-wrap",
          fontFamily: "inherit",
          margin: "8px 0 0",
          fontSize: 13,
          lineHeight: 1.4,
        }}
      >
        {body.join("\n")}
      </pre>

      <div
        style={{
          marginTop: 8,
          fontWeight: 700,
          color: "#b91c1c",
          letterSpacing: 0.2,
        }}
      >
        {disclaimer}
      </div>
    </div>
  );
}

export default SignalCard;
