import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { describe, it, expect, vi } from "vitest";
import { LevelForm } from "./LevelForm";
import type { LevelDto } from "../lib/types";

const base: LevelDto = {
  source: "manual",
  sourceSymbol: "SPX",
  tradeSymbol: "ES",
  levelPrice: 6425.0,
  levelType: "CALL_WALL",
  bias: "Resistance",
  strength: 9,
  notes: "",
};

describe("LevelForm", () => {
  it("surfaces client validation error for out-of-range strength", async () => {
    const onSubmit = vi.fn().mockResolvedValue([]);
    render(
      <LevelForm
        initial={{ ...base, strength: 99 }}
        onSubmit={onSubmit}
        onDone={() => {}}
      />
    );

    fireEvent.click(screen.getByRole("button", { name: /save/i }));

    expect(
      await screen.findByText(/strength must be between 1 and 10/i)
    ).toBeInTheDocument();
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it("surfaces server (400) field errors inline", async () => {
    const onSubmit = vi.fn().mockResolvedValue(["level_price must be > 0"]);
    render(<LevelForm initial={base} onSubmit={onSubmit} onDone={() => {}} />);

    fireEvent.click(screen.getByRole("button", { name: /save/i }));

    await waitFor(() => expect(onSubmit).toHaveBeenCalled());
    expect(
      await screen.findByText(/level_price must be > 0/i)
    ).toBeInTheDocument();
  });

  it("calls onDone after a clean submit", async () => {
    const onSubmit = vi.fn().mockResolvedValue([]);
    const onDone = vi.fn();
    render(<LevelForm initial={base} onSubmit={onSubmit} onDone={onDone} />);

    fireEvent.click(screen.getByRole("button", { name: /save/i }));

    await waitFor(() => expect(onDone).toHaveBeenCalled());
  });
});
