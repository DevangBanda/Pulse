import { render, screen } from "@testing-library/react";
import { describe, it, expect } from "vitest";
import { SignalCard } from "./SignalCard";
import type { SignalDto } from "../lib/types";

const signal: SignalDto = {
  id: "11111111-1111-1111-1111-111111111111",
  symbol: "ES",
  direction: "Short",
  setupType: "SellersNotRewarded",
  levelPrice: 6425.0,
  levelType: "CALL_WALL",
  levelStrength: 9,
  levelId: "22222222-2222-2222-2222-222222222222",
  entryReference: 6425.0,
  invalidation: 6427.5,
  target1: 6420.0,
  target2: null,
  absorptionScore: 8.0,
  liquidityScore: 7.5,
  marketContextScore: 5.0,
  finalScore: 8.2,
  timestampUtc: "2026-06-28T20:30:00Z",
  features: {
    distanceToLevelTicks: 4,
    aggBuyVolume5s: 1850,
    maxFavorableMoveTicks: 2,
  },
} as unknown as SignalDto;

describe("SignalCard", () => {
  it("renders the mandatory disclaimer", () => {
    render(<SignalCard signal={signal} />);
    expect(screen.getByText(/Manual confirmation required\./i)).toBeInTheDocument();
  });

  it("shows symbol, direction and score", () => {
    render(<SignalCard signal={signal} />);
    expect(screen.getByText(/ES SHORT/)).toBeInTheDocument();
    expect(screen.getByTestId("score-badge")).toHaveTextContent("8.2");
  });

  it("colors the score badge by band (valid -> green)", () => {
    render(<SignalCard signal={signal} />);
    const badge = screen.getByTestId("score-badge");
    expect(badge).toHaveStyle({ backgroundColor: "#15803d" });
  });

  it("applies a muted style in watch-lane mode", () => {
    render(<SignalCard signal={signal} muted />);
    expect(screen.getByTestId("signal-card")).toHaveAttribute("data-muted", "true");
  });
});
