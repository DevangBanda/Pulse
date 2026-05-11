import { render, screen } from "@testing-library/react";
import { describe, it, expect } from "vitest";
import { HealthBanner } from "./HealthBanner";

describe("HealthBanner", () => {
  it("shows Connected with no suppression when all symbols are healthy", () => {
    render(<HealthBanner states={{ ES: "Connected", NQ: "Connected" }} />);
    expect(screen.getByTestId("health-banner")).toHaveAttribute("data-worst", "Connected");
    expect(screen.getByText(/signals active/i)).toBeInTheDocument();
  });

  it("reflects Degraded for a symbol and notes suppression", () => {
    render(<HealthBanner states={{ ES: "Degraded", NQ: "Connected" }} />);
    expect(screen.getByTestId("health-banner")).toHaveAttribute("data-worst", "Degraded");
    expect(screen.getByText(/ES/)).toBeInTheDocument();
    expect(screen.getByText(/suppressed/i)).toBeInTheDocument();
  });

  it("reflects Stale", () => {
    render(<HealthBanner states={{ ES: "Stale" }} />);
    expect(screen.getByTestId("health-banner")).toHaveAttribute("data-worst", "Stale");
  });

  it("reflects Disconnected", () => {
    render(<HealthBanner states={{ ES: "Disconnected" }} />);
    expect(screen.getByTestId("health-banner")).toHaveAttribute("data-worst", "Disconnected");
    expect(screen.getByText(/reconnecting/i)).toBeInTheDocument();
  });
});
