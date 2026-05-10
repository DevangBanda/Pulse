import type { SignalDto } from "./types";

export type BandName = "ignore" | "watch" | "weak" | "valid" | "aplus";

// Interpretation bands (04 §4). Labels, not gates.
export function scoreBand(final: number): BandName {
  if (final < 5.0) return "ignore";
  if (final < 6.5) return "watch";
  if (final < 7.5) return "weak";
  if (final < 8.5) return "valid";
  return "aplus";
}

// Color per band for the score badge (08 §7). CSS color tokens.
export function bandColor(final: number): string {
  switch (scoreBand(final)) {
    case "ignore": return "#6b7280"; // gray
    case "watch":  return "#a16207"; // amber
    case "weak":   return "#ca8a04"; // yellow
    case "valid":  return "#15803d"; // green
    case "aplus":  return "#065f46"; // deep green
  }
}

function pretty(levelType: string): string {
  const map: Record<string, string> = {
    CALL_WALL: "Call Wall", PUT_WALL: "Put Wall",
    GAMMA_SUPPORT: "Gamma Support", GAMMA_RESISTANCE: "Gamma Resistance",
  };
  return map[levelType] ?? levelType.replace(/_/g, " ");
}

// Canonical alert text mirrored client-side (04 §7) so the card shows the SAME
// wording as the desktop/sound alert. Always ends "Manual confirmation required."
export function formatAlertText(s: SignalDto): string {
  const dir = s.direction === "Short" ? "SHORT" : "LONG";
  const band = scoreBand(s.finalScore).toUpperCase().replace("APLUS", "A+");
  const biasWord = s.direction === "Short" ? "Resistance" : "Support";
  const dist = Math.round(s.features?.distanceToLevelTicks ?? 0);
  const aggWord = s.direction === "Short" ? "buy" : "sell";
  const aggVol = Math.round(
    s.direction === "Short"
      ? (s.features?.aggBuyVolume5s ?? 0)
      : (s.features?.aggSellVolume5s ?? 0),
  );
  const reward = Math.round(s.features?.maxFavorableMoveTicks ?? 0);
  const accept = s.direction === "Short" ? "above" : "below";
  return [
    `${s.symbol} ${dir} ${band} — ${s.levelPrice.toFixed(2)}`,
    `Level: ${pretty(s.levelType)} / ${biasWord} · strength ${s.levelStrength}/10`,
    `✓ within ${dist} ticks · ✓ 5s ${aggWord} vol ${aggVol.toLocaleString()} · ✓ max reward ${reward} ticks`,
    `Signal score: ${s.finalScore.toFixed(1)} / 10`,
    `Invalidation: acceptance ${accept} ${s.invalidation.toFixed(2)}`,
    `Manual confirmation required.`,
  ].join("\n");
}
