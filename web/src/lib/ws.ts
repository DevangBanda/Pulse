import type { MetricsFrame, FeedHealthState } from "./types";
import { useStore } from "./store";

const WS_URL = `ws://${window.location.hostname}:5000/ws`;

interface RawFrame {
  type: string;
  seq?: number;
  [key: string]: unknown;
}

let socket: WebSocket | null = null;

export function connectWs(): void {
  if (socket && socket.readyState < WebSocket.CLOSING) return;

  socket = new WebSocket(WS_URL);

  socket.onmessage = (event: MessageEvent<string>) => {
    let frame: RawFrame;
    try {
      frame = JSON.parse(event.data) as RawFrame;
    } catch {
      return;
    }

    const store = useStore;
    switch (frame.type) {
      case "hello":
        // no store update needed for hello
        break;
      case "quote":
        // quote frames handled by components directly if needed
        break;
      case "signal":
        // signal frames handled by components directly if needed
        break;
      case "health":
        store.getState().setHealth(
          frame.symbol as string,
          frame.state as FeedHealthState,
        );
        break;
      case "metrics":
        store.getState().setMetrics(frame.metrics as MetricsFrame);
        break;
      default:
        break;
    }
  };

  socket.onclose = () => {
    socket = null;
    // reconnect after 3 s
    setTimeout(connectWs, 3000);
  };

  socket.onerror = () => {
    socket?.close();
  };
}
