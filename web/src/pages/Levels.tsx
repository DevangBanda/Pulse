import { useEffect, useState } from "react";
import type { LevelDto } from "../lib/types";
import {
  listLevels,
  createLevel,
  updateLevel,
  deleteLevel,
  ApiError,
} from "../lib/api";
import { LevelForm } from "../components/LevelForm";

export function Levels() {
  const [levels, setLevels] = useState<LevelDto[]>([]);
  const [editing, setEditing] = useState<LevelDto | null>(null);
  const [showForm, setShowForm] = useState(false);

  async function refresh() {
    setLevels(await listLevels(undefined, true));
  }

  useEffect(() => {
    void refresh();
  }, []);

  async function submit(dto: LevelDto): Promise<string[]> {
    try {
      if (dto.id) await updateLevel(dto.id, dto);
      else await createLevel(dto);
      await refresh();
      return [];
    } catch (e) {
      if (e instanceof ApiError)
        return e.fieldErrors.length
          ? e.fieldErrors
          : [`server error ${e.status}`];
      return ["network error"];
    }
  }

  async function remove(id: string) {
    await deleteLevel(id);
    await refresh();
  }

  return (
    <div>
      <h1>Levels</h1>
      <button
        onClick={() => {
          setEditing(null);
          setShowForm(true);
        }}
      >
        Add level
      </button>

      {showForm && (
        <LevelForm
          initial={editing ?? undefined}
          onSubmit={submit}
          onDone={() => setShowForm(false)}
        />
      )}

      <table
        style={{ marginTop: 16, borderCollapse: "collapse", width: "100%" }}
      >
        <thead>
          <tr>
            <th align="left">Symbol</th>
            <th align="left">Price</th>
            <th align="left">Type</th>
            <th align="left">Bias</th>
            <th align="left">Strength</th>
            <th></th>
          </tr>
        </thead>
        <tbody>
          {levels.map((l) => (
            <tr key={l.id}>
              <td>{l.tradeSymbol}</td>
              <td>{l.levelPrice.toFixed(2)}</td>
              <td>{l.levelType}</td>
              <td>{l.bias}</td>
              <td>{l.strength}</td>
              <td>
                <button
                  onClick={() => {
                    setEditing(l);
                    setShowForm(true);
                  }}
                >
                  Edit
                </button>
                <button onClick={() => l.id && remove(l.id)}>Delete</button>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

export default Levels;
