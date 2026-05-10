import { create } from "zustand";
import type { MetricsFrame, FeedHealthState } from "./types";

interface AppState {
  metrics: MetricsFrame | null;
  healthBySymbol: Record<string, FeedHealthState>;
  showWatchLane: boolean;
  setMetrics: (m: MetricsFrame) => void;
  setHealth: (symbol: string, state: FeedHealthState) => void;
  toggleWatchLane: () => void;
}

export const useStore = create<AppState>((set) => ({
  metrics: null,
  healthBySymbol: {},
  showWatchLane: false,
  setMetrics: (m) => set({ metrics: m }),
  setHealth: (symbol, state) =>
    set((s) => ({ healthBySymbol: { ...s.healthBySymbol, [symbol]: state } })),
  toggleWatchLane: () => set((s) => ({ showWatchLane: !s.showWatchLane })),
}));
