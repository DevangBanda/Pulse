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
