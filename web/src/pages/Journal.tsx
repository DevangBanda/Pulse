import { useEffect, useState } from "react";
import type { SignalDto, SignalDetailDto, OutcomeDto } from "../lib/types";
import { querySignals, getSignal, upsertOutcome, addTag } from "../lib/api";
import { scoreBand, bandColor } from "../lib/scoreBand";

export function Journal() {
  const [rows, setRows] = useState<SignalDto[]>([]);
  const [symbol, setSymbol] = useState("");
  const [minScore, setMinScore] = useState<string>("");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [selected, setSelected] = useState<SignalDetailDto | null>(null);

  async function run() {
    setRows(await querySignals({
      symbol: symbol || undefined,
      from: from || undefined,
      to: to || undefined,
      minScore: minScore ? Number(minScore) : undefined,
    }));
  }

  useEffect(() => { void run(); }, []);

  async function open(id: string) {
    setSelected(await getSignal(id));
  }

  return (
    <div>
      <h1>Journal</h1>
      <div style={{ display: "flex", gap: 8, marginBottom: 12, flexWrap: "wrap" }}>
        <input
          placeholder="symbol"
          value={symbol}
          onChange={(e) => setSymbol(e.target.value)}
        />
        <input
          type="datetime-local"
          value={from}
          onChange={(e) => setFrom(e.target.value)}
        />
        <input
          type="datetime-local"
          value={to}
          onChange={(e) => setTo(e.target.value)}
        />
        <input
          type="number"
          placeholder="min score"
          value={minScore}
          onChange={(e) => setMinScore(e.target.value)}
          style={{ width: 100 }}
        />
        <button onClick={() => void run()}>Filter</button>
      </div>

      <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
        <thead>
          <tr style={{ borderBottom: "2px solid #e5e7eb", textAlign: "left" }}>
            <th style={{ padding: "4px 8px" }}>Time (UTC)</th>
            <th style={{ padding: "4px 8px" }}>Symbol</th>
            <th style={{ padding: "4px 8px" }}>Direction</th>
            <th style={{ padding: "4px 8px" }}>Setup</th>
            <th style={{ padding: "4px 8px" }}>Level</th>
            <th style={{ padding: "4px 8px" }}>Score</th>
            <th style={{ padding: "4px 8px" }}>Band</th>
          </tr>
        </thead>
        <tbody>
          {rows.length === 0 && (
            <tr>
              <td colSpan={7} style={{ padding: "12px 8px", color: "#9ca3af" }}>
                No signals found. Adjust filters and press Filter.
              </td>
            </tr>
          )}
          {rows.map((row) => (
            <tr
              key={row.id}
              onClick={() => void open(row.id)}
              style={{
                borderBottom: "1px solid #f3f4f6",
                cursor: "pointer",
              }}
              onMouseEnter={(e) => (e.currentTarget.style.background = "#f9fafb")}
              onMouseLeave={(e) => (e.currentTarget.style.background = "")}
            >
              <td style={{ padding: "4px 8px" }}>{row.timestampUtc}</td>
              <td style={{ padding: "4px 8px" }}>{row.symbol}</td>
              <td style={{ padding: "4px 8px" }}>{row.direction}</td>
              <td style={{ padding: "4px 8px" }}>{row.setupType}</td>
              <td style={{ padding: "4px 8px" }}>{row.levelPrice}</td>
              <td style={{ padding: "4px 8px" }}>{row.finalScore.toFixed(1)}</td>
              <td style={{ padding: "4px 8px" }}>
                <span style={{
                  background: bandColor(row.finalScore),
                  color: "#fff",
                  borderRadius: 4,
                  padding: "1px 6px",
                  fontSize: 11,
                }}>
                  {scoreBand(row.finalScore)}
                </span>
              </td>
            </tr>
          ))}
        </tbody>
      </table>

      {selected && (
        <SignalDetail
          detail={selected}
          onClose={() => setSelected(null)}
          onChanged={() => void open(selected.signal.id)}
        />
      )}
    </div>
  );
}

function SignalDetail({
  detail, onClose, onChanged,
}: {
  detail: SignalDetailDto;
  onClose: () => void;
  onChanged: () => void;
}) {
  const s = detail.signal;
  const [result, setResult] = useState<OutcomeDto["result"]>(detail.outcome?.result ?? null);
  const [grade, setGrade] = useState(detail.outcome?.userGrade ?? "");
  const [notes, setNotes] = useState(detail.outcome?.userNotes ?? "");
  const [wasTaken, setWasTaken] = useState<boolean>(detail.outcome?.wasTaken ?? false);
  const [newTag, setNewTag] = useState("");

  async function saveOutcome() {
    await upsertOutcome(s.id, {
      wasTaken, result, userGrade: grade || null, userNotes: notes || null,
    });
    onChanged();
  }

  async function submitTag() {
    if (!newTag.trim()) return;
    await addTag(s.id, newTag.trim());
    setNewTag("");
    onChanged();
  }

  return (
    <div data-testid="signal-detail" style={{
      position: "fixed", right: 0, top: 0, bottom: 0, width: 380,
      background: "#fff", borderLeft: "1px solid #e5e7eb", padding: 16, overflow: "auto",
      boxShadow: "-4px 0 12px rgba(0,0,0,0.08)",
    }}>
      <button onClick={onClose} style={{ float: "right" }}>Close</button>
      <h2 style={{ marginTop: 0 }}>
        {s.symbol} {s.direction} @ {s.levelPrice}
      </h2>
      <p style={{ color: "#6b7280", fontSize: 12, margin: "0 0 8px" }}>
        {s.timestampUtc} &nbsp;&bull;&nbsp; {s.setupType}
      </p>
      <p>
        <strong>Score:</strong>{" "}
        <span style={{
          background: bandColor(s.finalScore),
          color: "#fff",
          borderRadius: 4,
          padding: "1px 6px",
          fontSize: 11,
        }}>
          {s.finalScore.toFixed(1)} — {scoreBand(s.finalScore)}
        </span>
      </p>
      <p><strong>Invalidation:</strong> {s.invalidation}</p>
      {s.target1 != null && <p><strong>Target 1:</strong> {s.target1}</p>}
      {s.target2 != null && <p><strong>Target 2:</strong> {s.target2}</p>}

      <hr style={{ margin: "12px 0" }} />
      <h3 style={{ marginTop: 0 }}>Outcome</h3>

      <label style={{ display: "flex", alignItems: "center", gap: 6, marginBottom: 8 }}>
        <input
          type="checkbox"
          checked={wasTaken}
          onChange={(e) => setWasTaken(e.target.checked)}
        />
        Alert was acted on
      </label>

      <label style={{ display: "block", marginBottom: 8 }}>
        Result:
        <select
          value={result ?? ""}
          onChange={(e) => setResult((e.target.value || null) as OutcomeDto["result"])}
          style={{ marginLeft: 8 }}
        >
          <option value="">—</option>
          <option value="WIN">WIN</option>
          <option value="LOSS">LOSS</option>
          <option value="SCRATCH">SCRATCH</option>
        </select>
      </label>

      <label style={{ display: "block", marginBottom: 8 }}>
        Grade:
        <input
          value={grade}
          onChange={(e) => setGrade(e.target.value)}
          placeholder="A / B / C"
          style={{ marginLeft: 8, width: 80 }}
        />
      </label>

      <label style={{ display: "block", marginBottom: 8 }}>
        Notes:
        <textarea
          value={notes}
          onChange={(e) => setNotes(e.target.value)}
          rows={3}
          style={{ display: "block", width: "100%", marginTop: 4, boxSizing: "border-box" }}
        />
      </label>

      <button onClick={() => void saveOutcome()}>Save outcome</button>

      <hr style={{ margin: "12px 0" }} />
      <h3 style={{ marginTop: 0 }}>Tags</h3>
      <div style={{ display: "flex", flexWrap: "wrap", gap: 4, marginBottom: 8 }}>
        {detail.tags.map((t) => (
          <span key={t} style={{
            background: "#e0f2fe", color: "#0369a1",
            borderRadius: 4, padding: "1px 8px", fontSize: 12,
          }}>{t}</span>
        ))}
        {detail.tags.length === 0 && <span style={{ color: "#9ca3af", fontSize: 12 }}>none</span>}
      </div>
      <input
        placeholder="add tag"
        value={newTag}
        onChange={(e) => setNewTag(e.target.value)}
        onKeyDown={(e) => { if (e.key === "Enter") void submitTag(); }}
        style={{ marginRight: 6 }}
      />
      <button onClick={() => void submitTag()}>Add tag</button>

      <hr style={{ margin: "12px 0" }} />
      <h3 style={{ marginTop: 0 }}>Snapshots</h3>
      <ul style={{ paddingLeft: 16, fontSize: 12 }}>
        {detail.snapshots.length === 0 && <li style={{ color: "#9ca3af" }}>none</li>}
        {detail.snapshots.map((sn, i) => (
          <li key={i}>{sn.snapshotType} @ {sn.feedTimeUtc}</li>
        ))}
      </ul>
    </div>
  );
}

export default Journal;
