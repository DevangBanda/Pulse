import { describe, it, expect } from "vitest";
import frames from "../__fixtures__/ws-frames.json";
import type { SignalDto, MetricsFrame, FeedHealthState } from "../types";

type Frame =
  | { type: "hello"; seq: number; serverTimeUtc: string; symbols: string[] }
  | { type: "health"; seq: number; symbol: string; state: FeedHealthState }
  | { type: "quote"; seq: number; symbol: string; bid: number; ask: number; last: number; feedTimeUtc: string }
  | { type: "signal"; seq: number; signal: SignalDto }
  | { type: "metrics"; seq: number; metrics: MetricsFrame };

describe("WS contract", () => {
  it("deserializes the recorded frame sequence into client types", () => {
    const parsed = frames as Frame[];

    // Sequence numbers are monotonic and start at 0 (gap detection contract, 08 §4).
    parsed.forEach((f, i) => expect(f.seq).toBe(i));

    const hello = parsed.find((f) => f.type === "hello");
    expect(hello).toBeDefined();
    expect((hello as Extract<Frame, { type: "hello" }>).symbols).toContain("ES");

    const health = parsed.find((f) => f.type === "health") as Extract<Frame, { type: "health" }>;
    const validStates: FeedHealthState[] = ["Connected", "Degraded", "Stale", "Disconnected"];
    expect(validStates).toContain(health.state);

    const sig = parsed.find((f) => f.type === "signal") as Extract<Frame, { type: "signal" }>;
    expect(sig.signal.symbol).toBe("ES");
    expect(sig.signal.direction).toBe("Short");
    expect(typeof sig.signal.finalScore).toBe("number");
    // features flattened to an object (08 §6)
    expect((sig.signal.features as Record<string, number>).distanceToLevelTicks).toBe(4);

    const metrics = parsed.find((f) => f.type === "metrics") as Extract<Frame, { type: "metrics" }>;
    expect(metrics.metrics.feedEventsPerSec.ES).toBeGreaterThan(0);
    expect(metrics.metrics.signalsSuppressedTotal.cooldown).toBe(2);
    expect(typeof metrics.metrics.processingLatencyP99Ms).toBe("number");
  });
});
