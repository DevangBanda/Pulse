// Wire types mirroring the server DTO + WS frames (08 §4,§6). Keep in sync with
// SignalBot.App.Web.SignalDto and WsFrames.cs (a contract test guards drift).

export interface SignalDto {
  id: string;
  symbol: string;
  direction: "Long" | "Short";
  setupType: "BuyersNotRewarded" | "SellersNotRewarded";
  levelPrice: number;
  levelType: string;
  levelStrength: number;
  levelId: string | null;
  entryReference: number;
  invalidation: number;
  target1: number | null;
  target2: number | null;
  absorptionScore: number;
  liquidityScore: number;
  marketContextScore: number;
  finalScore: number;
  timestampUtc: string;
  features: Record<string, number>;
}

export interface HelloFrame { type: "hello"; seq: number; serverTimeUtc: string; symbols: string[]; }
export interface QuoteFrame { type: "quote"; seq: number; symbol: string; bid: number; ask: number; last: number; feedTimeUtc: string; }
export interface SignalFrame { type: "signal"; seq: number; signal: SignalDto; }
export type WsFrame = HelloFrame | QuoteFrame | SignalFrame;

// ---- 0.6 additions ----

export type FeedHealthState = "Connected" | "Degraded" | "Stale" | "Disconnected";

export interface LevelDto {
  id?: string;
  source: string;
  sourceSymbol: string;
  tradeSymbol: string;
  levelPrice: number;
  levelType: string;
  bias: "Support" | "Resistance" | "Magnet";
  strength: number;
  notes: string;
  validFromUtc?: string | null;
  validUntilUtc?: string | null;
}

export interface OutcomeDto {
  wasTaken?: boolean | null;
  result?: "WIN" | "LOSS" | "SCRATCH" | null;
  entryPrice?: number | null;
  exitPrice?: number | null;
  stopPrice?: number | null;
  targetPrice?: number | null;
  mfeTicks?: number | null;
  maeTicks?: number | null;
  realizedR?: number | null;
  maxPossibleR?: number | null;
  userGrade?: string | null;
  userNotes?: string | null;
}

export interface SnapshotDto {
  snapshotType: string;
  jsonPayload: string;
  feedTimeUtc: string;
}

export interface SignalDetailDto {
  signal: SignalDto;
  outcome: OutcomeDto | null;
  snapshots: SnapshotDto[];
  tags: string[];
}

export interface MetricsFrame {
  feedEventsPerSec: Record<string, number>;
  channelDepths: Record<string, number>;
  signalsEmittedTotal: Record<string, number>;
  signalsSuppressedTotal: Record<string, number>;
  processingLatencyP50Ms: number;
  processingLatencyP99Ms: number;
  reconnectsTotal: number;
  alertDroppedTotal: number;
  wsDroppedTotal: number;
  inputOverloadTotal: number;
}

export interface HealthFrame {
  symbols: Record<string, FeedHealthState>;
  healthy: boolean;
}

export interface FieldError {
  errors: string[];
}
