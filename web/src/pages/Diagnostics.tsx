import { useEffect, useState } from "react";
import type { MetricsFrame, FeedHealthState } from "../lib/types";
import { getHealth, getMetrics } from "../lib/api";
import { HealthBanner } from "../components/HealthBanner";
import { useStore } from "../lib/store";

export function Diagnostics() {
  // Prefer the live metrics frame from the store; fall back to a REST snapshot.
  const liveMetrics = useStore((s) => s.metrics);
  const healthBySymbol = useStore((s) => s.healthBySymbol);
  const [metrics, setMetrics] = useState<MetricsFrame | null>(liveMetrics);
  const [restHealth, setRestHealth] = useState<Record<string, FeedHealthState>>({});

  useEffect(() => {
    if (!liveMetrics) void getMetrics().then(setMetrics);
    if (Object.keys(healthBySymbol).length === 0) {
      void getHealth().then((h) => setRestHealth(h.symbols));
    }
  }, [liveMetrics, healthBySymbol]);

  const m = liveMetrics ?? metrics;
  const states = Object.keys(healthBySymbol).length ? healthBySymbol : restHealth;

  return (
    <div>
      <h1>Diagnostics</h1>
      <HealthBanner states={states} />

      {!m ? <p>Loading metrics…</p> : (
        <div style={{ display: "grid", gap: 16 }}>
          <Section title="Feed events / sec">
            <KvTable data={m.feedEventsPerSec} format={(v) => v.toFixed(1)} />
          </Section>

          <Section title="Processing latency (ms)">
            <div>p50: {m.processingLatencyP50Ms.toFixed(2)} · p99: {m.processingLatencyP99Ms.toFixed(2)}</div>
          </Section>

          <Section title="Channel depths">
            <KvTable data={m.channelDepths} format={(v) => String(v)} />
          </Section>

          <Section title="Signals emitted">
            <KvTable data={m.signalsEmittedTotal} format={(v) => String(v)} />
          </Section>

          <Section title="Signals suppressed (by reason)">
            <KvTable data={m.signalsSuppressedTotal} format={(v) => String(v)} />
          </Section>

          <Section title="Reliability">
            <div>reconnects: {m.reconnectsTotal}</div>
            <div>alert drops: {m.alertDroppedTotal}</div>
            <div>ws drops: {m.wsDroppedTotal}</div>
            <div>input overload: {m.inputOverloadTotal}</div>
          </Section>
        </div>
      )}
    </div>
  );
}

function Section({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <section>
      <h3 style={{ margin: "0 0 4px" }}>{title}</h3>
      {children}
    </section>
  );
}

function KvTable<T extends number>({
  data, format,
}: { data: Record<string, T>; format: (v: T) => string }) {
  const entries = Object.entries(data);
  if (entries.length === 0) return <div style={{ color: "#6b7280" }}>—</div>;
  return (
    <table style={{ borderCollapse: "collapse" }}>
      <tbody>
        {entries.map(([k, v]) => (
          <tr key={k}>
            <td style={{ paddingRight: 16 }}>{k}</td>
            <td style={{ fontVariantNumeric: "tabular-nums" }}>{format(v)}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

export default Diagnostics;
