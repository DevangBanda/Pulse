import { useEffect, useState } from "react";
import { Levels } from "./pages/Levels";
import { Journal } from "./pages/Journal";
import { Diagnostics } from "./pages/Diagnostics";

function useHash() {
  const [hash, setHash] = useState(() => window.location.hash);
  useEffect(() => {
    const handler = () => setHash(window.location.hash);
    window.addEventListener("hashchange", handler);
    return () => window.removeEventListener("hashchange", handler);
  }, []);
  return hash;
}

export default function App() {
  const hash = useHash();

  let page: React.ReactNode;
  if (hash === "#/levels") {
    page = <Levels />;
  } else if (hash === "#/signals") {
    page = <Journal />;
  } else if (hash === "#/health") {
    page = <Diagnostics />;
  } else {
    page = <p>Dashboard — V0 scaffold</p>;
  }

  return (
    <div style={{ fontFamily: "monospace", padding: "1rem" }}>
      <h1>GEX-L2 Signal Bot</h1>
      <nav style={{ marginBottom: "1rem" }}>
        <a href="#/">Dashboard</a>
        {" | "}
        <a href="#/levels">Levels</a>
        {" | "}
        <a href="#/signals">Journal</a>
        {" | "}
        <a href="#/health">Diagnostics</a>
      </nav>
      {page}
    </div>
  );
}
