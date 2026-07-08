# GEX-L2 Signal Bot — Project Instructions

Local-first **futures signal assistant** for ES/NQ. It watches Level 2/DOM + Time & Sales for absorption near manually entered GEX/options levels and emits **manual** trade alerts. It is a signal bot only — it must never place, route, or automate orders.

Goal: prove the edge exists before paying for expensive data (QuantData, MBO/L3).

Full engineering plan: [docs/Plan_Overview.md](docs/Plan_Overview.md) — read it before non-trivial work.

**Before starting ANY task, read [docs/learnings.md](docs/learnings.md)** — it is a running log of mistakes found in past code reviews. Apply its lessons so the same mistakes are not repeated. **After any code review where you find something wrong, append a short entry to `docs/learnings.md`** summarizing the type of mistake (follow the format in that file).

## Current scope

Two versions only for now:
- **Version 0** — live MVP: manual levels + live L2 + Time & Sales + absorption alerts + SQLite journal.
- **Version 1** — research platform: forward-test journal + replay + analytics + parameter tuning, to decide whether the edge is worth automating.

**Included now:** manual GEX/options levels, L2/DOM, Time & Sales, aggressor classification, absorption detection (buyers/sellers not rewarded), signal scoring, local alerts, SQLite journal, replay (V1).

**Explicitly excluded (do NOT build):** QuantData API, MBO/L3/order-by-order data, Bookmap dependency, automated execution, broker order routing, prop-firm auto trading, ML models, cloud deployment.

## Tech stack

- **Backend:** C# / .NET 8 (real-time hot path).
- **Frontend:** React + Vite, fed by a WebSocket from the backend.
- **Storage:** SQLite (V0); + Parquet for recordings (V1).
- **Config:** `appsettings.json`, `config/manual-levels.json`.
- **Execution:** disabled. Manual trading only.

Python may be added later for research notebooks / parameter analysis — not on the hot path.

## Architecture rules (must hold without rewrite)

- **Provider abstraction:** levels flow through `ILevelProvider`. V0 uses `ManualJsonLevelProvider`; a future `QuantDataLevelProvider` must drop in without touching downstream code.
- **Adapter abstraction:** market data flows through `IMarketDataAdapter` so fake / live / replay feeds are interchangeable.
- **Engine isolation:** `SignalEngine` depends only on normalized `OptionsLevel` objects and adapter events — never on JSON files, QuantData formats, or whether events are live/fake/replayed.
- **Separation:** keep signal generation separate from alerts and from storage.
- **Replay parity:** replay uses the **same** `SignalEngine` as live, driven by **historical event timestamps**, never `DateTime.Now`.
- **Hot path:** never block market-data processing with UI/DB/file work. Prefer correctness and testability over micro-optimization.

## Engineering rules for Claude Code

1. Keep execution disabled. Do not build order placement.
2. Keep QuantData out of Version 0 and Version 1.
3. Keep MBO/L3 out of Version 0 and Version 1.
4. Use provider abstractions so QuantData can be added later.
5. Use market-data adapter abstractions so live/replay/fake feeds are interchangeable.
6. Keep signal generation separate from alerts.
7. Keep signal generation separate from storage.
8. Do not block market-data processing with UI/database/file work.
9. Start with correctness and testability before micro-optimizing.
10. Every signal must include enough metadata for later analysis.
11. Replay mode must use the same signal engine as live mode.
12. Replay mode must use historical event timestamps, not wall-clock time.
13. Add unit tests for core signal logic before connecting real feeds.
14. Use manual levels as the only level source for now.
15. Treat this as a decision-support tool, not a trading automation system.

## Safety / compliance boundary

This project is trading **decision support and research**. Manual execution only.

Never build: automatic order placement, broker execution adapters, copy-trading, account replication, prop-firm rule bypass, or any hidden automation.

Alerts are advisory only (e.g. `ES SHORT WATCH — 6425.00 / score 8.2 / manual confirmation required`). The bot must never emit or perform actions like "sell now", submit/flatten orders, or copy trades to prop accounts.

# context-mode — MANDATORY routing rules

You have context-mode MCP tools available. These rules are NOT optional — they protect your context window from flooding. A single unrouted command can dump 56 KB into context and waste the entire session.

Very important rule : Do not add Claude Code as a co-author in any of the commits. 

## BLOCKED commands — do NOT attempt these

### curl / wget — BLOCKED
Any Bash command containing `curl` or `wget` is intercepted and replaced with an error message. Do NOT retry.
Instead use:
- `ctx_fetch_and_index(url, source)` to fetch and index web pages
- `ctx_execute(language: "javascript", code: "const r = await fetch(...)")` to run HTTP calls in sandbox

### Inline HTTP — BLOCKED
Any Bash command containing `fetch('http`, `requests.get(`, `requests.post(`, `http.get(`, or `http.request(` is intercepted and replaced with an error message. Do NOT retry with Bash.
Instead use:
- `ctx_execute(language, code)` to run HTTP calls in sandbox — only stdout enters context

### WebFetch — BLOCKED
WebFetch calls are denied entirely. The URL is extracted and you are told to use `ctx_fetch_and_index` instead.
Instead use:
- `ctx_fetch_and_index(url, source)` then `ctx_search(queries)` to query the indexed content

## REDIRECTED tools — use sandbox equivalents

### Bash (>20 lines output)
Bash is ONLY for: `git`, `mkdir`, `rm`, `mv`, `cd`, `ls`, `npm install`, `pip install`, and other short-output commands.
For everything else, use:
- `ctx_batch_execute(commands, queries)` — run multiple commands + search in ONE call
- `ctx_execute(language: "shell", code: "...")` — run in sandbox, only stdout enters context

### Read (for analysis)
If you are reading a file to **Edit** it → Read is correct (Edit needs content in context).
If you are reading to **analyze, explore, or summarize** → use `ctx_execute_file(path, language, code)` instead. Only your printed summary enters context. The raw file content stays in the sandbox.

### Grep (large results)
Grep results can flood context. Use `ctx_execute(language: "shell", code: "grep ...")` to run searches in sandbox. Only your printed summary enters context.

## Tool selection hierarchy

1. **GATHER**: `ctx_batch_execute(commands, queries)` — Primary tool. Runs all commands, auto-indexes output, returns search results. ONE call replaces 30+ individual calls.
2. **FOLLOW-UP**: `ctx_search(queries: ["q1", "q2", ...])` — Query indexed content. Pass ALL questions as array in ONE call.
3. **PROCESSING**: `ctx_execute(language, code)` | `ctx_execute_file(path, language, code)` — Sandbox execution. Only stdout enters context.
4. **WEB**: `ctx_fetch_and_index(url, source)` then `ctx_search(queries)` — Fetch, chunk, index, query. Raw HTML never enters context.
5. **INDEX**: `ctx_index(content, source)` — Store content in FTS5 knowledge base for later search.

## Subagent routing

When spawning subagents (Agent/Task tool), the routing block is automatically injected into their prompt. Bash-type subagents are upgraded to general-purpose so they have access to MCP tools. You do NOT need to manually instruct subagents about context-mode.

## Output constraints

- Keep responses under 500 words.
- Write artifacts (code, configs, PRDs) to FILES — never return them as inline text. Return only: file path + 1-line description.
- When indexing content, use descriptive source labels so others can `ctx_search(source: "label")` later.

## ctx commands

| Command | Action |
|---------|--------|
| `ctx stats` | Call the `ctx_stats` MCP tool and display the full output verbatim |
| `ctx doctor` | Call the `ctx_doctor` MCP tool, run the returned shell command, display as checklist |
| `ctx upgrade` | Call the `ctx_upgrade` MCP tool, run the returned shell command, display as checklist |
