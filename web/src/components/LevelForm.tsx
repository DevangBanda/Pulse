import { useState } from "react";
import type { LevelDto } from "../lib/types";

interface Props {
  initial?: LevelDto;
  onSubmit: (dto: LevelDto) => Promise<string[]>; // returns server field errors ([] = ok)
  onDone: () => void;
}

const EMPTY: LevelDto = {
  source: "manual",
  sourceSymbol: "",
  tradeSymbol: "ES",
  levelPrice: 0,
  levelType: "CALL_WALL",
  bias: "Resistance",
  strength: 5,
  notes: "",
};

// Optimistic client checks mirroring LevelValidator; the SERVER is authoritative.
export function validateLevelClient(dto: LevelDto): string[] {
  const errors: string[] = [];
  if (!dto.sourceSymbol.trim()) errors.push("source symbol is required");
  if (!dto.tradeSymbol.trim()) errors.push("trade symbol is required");
  if (!(dto.levelPrice > 0)) errors.push("level price must be > 0");
  if (!dto.levelType.trim()) errors.push("level type is required");
  if (dto.strength < 1 || dto.strength > 10)
    errors.push("strength must be between 1 and 10");
  return errors;
}

export function LevelForm({ initial, onSubmit, onDone }: Props) {
  const [dto, setDto] = useState<LevelDto>(initial ?? EMPTY);
  const [errors, setErrors] = useState<string[]>([]);
  const [busy, setBusy] = useState(false);

  const set = <K extends keyof LevelDto>(k: K, v: LevelDto[K]) =>
    setDto((d) => ({ ...d, [k]: v }));

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault();
    const clientErrors = validateLevelClient(dto);
    if (clientErrors.length > 0) {
      setErrors(clientErrors);
      return;
    }

    setBusy(true);
    try {
      const serverErrors = await onSubmit(dto);
      if (serverErrors.length > 0) {
        setErrors(serverErrors);
        return;
      }
      setErrors([]);
      onDone();
    } finally {
      setBusy(false);
    }
  }

  return (
    <form
      onSubmit={handleSubmit}
      data-testid="level-form"
      style={{ display: "grid", gap: 8, maxWidth: 420 }}
    >
      <label>
        Source symbol
        <input
          value={dto.sourceSymbol}
          onChange={(e) => set("sourceSymbol", e.target.value)}
        />
      </label>
      <label>
        Trade symbol
        <input
          value={dto.tradeSymbol}
          onChange={(e) => set("tradeSymbol", e.target.value)}
        />
      </label>
      <label>
        Level price
        <input
          type="number"
          step="0.25"
          value={dto.levelPrice}
          onChange={(e) => set("levelPrice", Number(e.target.value))}
        />
      </label>
      <label>
        Level type
        <input
          value={dto.levelType}
          onChange={(e) => set("levelType", e.target.value)}
        />
      </label>
      <label>
        Bias
        <select
          value={dto.bias}
          onChange={(e) => set("bias", e.target.value as LevelDto["bias"])}
        >
          <option value="Support">Support</option>
          <option value="Resistance">Resistance</option>
          <option value="Magnet">Magnet</option>
        </select>
      </label>
      <label>
        Strength (1-10)
        <input
          type="number"
          value={dto.strength}
          onChange={(e) => set("strength", Number(e.target.value))}
        />
      </label>
      <label>
        Notes
        <input
          value={dto.notes}
          onChange={(e) => set("notes", e.target.value)}
        />
      </label>

      {errors.length > 0 && (
        <ul data-testid="field-errors" style={{ color: "#b91c1c", margin: 0 }}>
          {errors.map((err) => (
            <li key={err}>{err}</li>
          ))}
        </ul>
      )}

      <button type="submit" disabled={busy}>
        Save
      </button>
    </form>
  );
}

export default LevelForm;
