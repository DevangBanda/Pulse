import type {
  LevelDto, OutcomeDto, SignalDetailDto, MetricsFrame, HealthFrame, SignalDto,
} from "./types";

export interface SignalQuery {
  symbol?: string;
  from?: string;   // ISO
  to?: string;     // ISO
  minScore?: number;
}

export const querySignals = (q: SignalQuery) =>
  fetch(`/api/signals?` + new URLSearchParams({
    ...(q.symbol ? { symbol: q.symbol } : {}),
    ...(q.from ? { from: q.from } : {}),
    ...(q.to ? { to: q.to } : {}),
    ...(q.minScore != null ? { minScore: String(q.minScore) } : {}),
  })).then(async (r) => {
    if (!r.ok) throw new ApiError(r.status, undefined);
    return (await r.json()) as SignalDto[];
  });

const API = "/api";

async function json<T>(res: Response): Promise<T> {
  if (!res.ok) {
    let body: unknown = undefined;
    try { body = await res.json(); } catch { /* non-JSON error body */ }
    throw new ApiError(res.status, body);
  }
  return (await res.json()) as T;
}

export class ApiError extends Error {
  constructor(public status: number, public body: unknown) {
    super(`HTTP ${status}`);
  }
  get fieldErrors(): string[] {
    const b = this.body as { errors?: string[] } | undefined;
    return b?.errors ?? [];
  }
}

export const listLevels = (symbol?: string, active = true) =>
  fetch(`${API}/levels?` + new URLSearchParams({
    ...(symbol ? { symbol } : {}), active: String(active),
  })).then(json<LevelDto[]>);

export const createLevel = (dto: LevelDto) =>
  fetch(`${API}/levels`, {
    method: "POST", headers: { "content-type": "application/json" },
    body: JSON.stringify(dto),
  }).then(json<LevelDto>);

export const updateLevel = (id: string, dto: LevelDto) =>
  fetch(`${API}/levels/${id}`, {
    method: "PUT", headers: { "content-type": "application/json" },
    body: JSON.stringify(dto),
  }).then(json<LevelDto>);

export const deleteLevel = (id: string) =>
  fetch(`${API}/levels/${id}`, { method: "DELETE" }).then((r) => {
    if (!r.ok) throw new ApiError(r.status, undefined);
  });

export const getSignal = (id: string) =>
  fetch(`${API}/signals/${id}`).then(json<SignalDetailDto>);

export const upsertOutcome = (id: string, dto: OutcomeDto) =>
  fetch(`${API}/signals/${id}/outcome`, {
    method: "PUT", headers: { "content-type": "application/json" },
    body: JSON.stringify(dto),
  }).then((r) => { if (!r.ok) throw new ApiError(r.status, undefined); });

export const addTag = (id: string, tag: string) =>
  fetch(`${API}/signals/${id}/tags`, {
    method: "POST", headers: { "content-type": "application/json" },
    body: JSON.stringify({ tag }),
  }).then((r) => { if (!r.ok) throw new ApiError(r.status, undefined); });

export const getHealth = () => fetch(`${API}/health`).then(json<HealthFrame>);
export const getMetrics = () => fetch(`${API}/metrics`).then(json<MetricsFrame>);
