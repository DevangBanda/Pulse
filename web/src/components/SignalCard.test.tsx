import { render, screen } from "@testing-library/react";
import { describe, it, expect } from "vitest";
import { SignalCard } from "./SignalCard";
import type { SignalDto } from "../lib/types";

const sample: SignalDto = {
  id: "11111111-1111-1111-1111-111111111111",
  symbol: "ES",
  direction: "Short",
  setupType: "BuyersNotRewarded",
  levelPrice: 6425.0,
  levelType: "CALL_WALL",
  levelStrength: 9,
  levelId: "22222222-2222-2222-2222-222222222222",
  entryReference: 6425.0,
  invalidation: 6427.0,
  target1: null,
  target2: null,
  absorptionScore: 8.0,
  liquidityScore: 5.0,
  marketContextScore: 5.0,
  finalScore: 8.2,
  timestampUtc: "2026-06-28T15:00:01.500Z",
  features: { AggBuyVolume5s: 500, DistanceToLevelTicks: 0 },
};

describe("SignalCard", () => {
  it("renders symbol, direction, level and score", () => {
    render(<SignalCard signal={sample} />);
    expect(screen.getByText(/ES SHORT WATCH/i)).toBeInTheDocument();
    expect(screen.getByText(/6425/)).toBeInTheDocument();
    expect(screen.getByText(/8\.2/)).toBeInTheDocument();
  });

  it("renders the mandatory manual-confirmation disclaimer", () => {
    render(<SignalCard signal={sample} />);
    expect(screen.getByText(/Manual confirmation required\./i)).toBeInTheDocument();
  });
});
