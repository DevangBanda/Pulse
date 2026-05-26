"""Convert a Databento MBP-10 DBN(.zst) file to the engine's JSONL session fixture.

Emits one `snapshot` (and on book resets), then incremental `level2` diffs and
`trade` events for the chosen front-month instrument. Off the hot path; not used
by the bot at runtime.
"""
import argparse
import json
import sys
from datetime import datetime, timezone

PRICE_SCALE = 1e-9  # DBN fixed-point integer price -> float


def diff_book(prev, curr):
    """Emit level2 events for prices that changed between prev and curr books.
    Books are {"Bid": {price: size}, "Ask": {price: size}}."""
    events = []
    for side in ("Bid", "Ask"):
        p, c = prev[side], curr[side]
        for price, size in c.items():
            if price not in p:
                events.append(_l2(side, "Add", price, size))
            elif p[price] != size:
                events.append(_l2(side, "Update", price, size))
        for price in p:
            if price not in c:
                # MBP-10 is a rolling top-10 snapshot, so a Delete may fire when a price
                # scrolls out of the top-10 window even if it still exists deeper in the book
                # — this is expected given the data source, not a data error.
                events.append(_l2(side, "Delete", price, 0))
    return events


def _l2(side, action, price, size):
    return {"kind": "level2", "side": side, "action": action,
            "price": round(price, 6), "size": int(size)}


def _ts(ns):
    return datetime.fromtimestamp(ns / 1e9, tz=timezone.utc).strftime("%Y-%m-%dT%H:%M:%S.%f")[:-3] + "Z"


def _levels_to_book(rec):
    """Top-10 book from an MBP-10 record's levels[] (drop empty/zero-size prices)."""
    bid, ask = {}, {}
    for lvl in rec.levels:
        if lvl.bid_sz > 0 and lvl.bid_px > 0:
            bid[round(lvl.bid_px * PRICE_SCALE, 6)] = int(lvl.bid_sz)
        if lvl.ask_sz > 0 and lvl.ask_px > 0:
            ask[round(lvl.ask_px * PRICE_SCALE, 6)] = int(lvl.ask_sz)
    return {"Bid": bid, "Ask": ask}


def _aggressor(side_char):
    # Databento `side` for a trade = aggressor side. 'B' buy, 'A' sell, else unknown.
    return {"B": "Buy", "A": "Sell"}.get(side_char, "Unknown")


def pick_front_month(store, symbol_filter):
    """Pass 1: instrument_id with the most trade volume = front month.

    If a symbology mapping is available, only count instruments whose raw symbol
    starts with `symbol_filter` (e.g. "NQ" matches "NQU6", "NQU2026"). Falls back
    to counting all instruments when the mapping is unavailable or yields no matches.
    """
    # Build a set of instrument_ids whose mapped raw symbol starts with symbol_filter.
    filtered_ids = None
    if symbol_filter:
        try:
            sym_map = store.symbology_map  # {instrument_id: raw_symbol_str}
            if sym_map:
                filtered_ids = {
                    iid for iid, raw in sym_map.items()
                    if isinstance(raw, str) and raw.startswith(symbol_filter)
                }
                if not filtered_ids:
                    print(
                        f"symbol filter '{symbol_filter}' not applied "
                        "(no symbology match); picking across all instruments",
                        file=sys.stderr,
                    )
                    filtered_ids = None
        except Exception:
            print(
                f"symbol filter '{symbol_filter}' not applied "
                "(no symbology match); picking across all instruments",
                file=sys.stderr,
            )
            filtered_ids = None

    vol = {}
    for rec in store:
        if getattr(rec, "action", "") == "T":
            iid = rec.instrument_id
            if filtered_ids is not None and iid not in filtered_ids:
                continue
            vol[iid] = vol.get(iid, 0) + int(rec.size)
    if not vol:
        raise SystemExit("No trade records found to pick a front month.")
    iid = max(vol, key=vol.get)
    return iid, vol[iid]


def convert(in_path, out_path, symbol, instrument_id, start_ns, end_ns):
    import databento as db
    store = db.DBNStore.from_file(in_path)

    if instrument_id is None:
        instrument_id, vol = pick_front_month(store, symbol)
        mapping = ""
        try:
            mapping = store.symbology_map.get(instrument_id, "")  # best effort
        except Exception:
            pass
        print(f"front-month instrument_id={instrument_id} volume={vol} symbol={mapping}", file=sys.stderr)

    prev_book = None
    seq = 0
    written = 0
    with open(out_path, "w") as out:
        for rec in store:
            if rec.instrument_id != instrument_id:
                continue
            ts = rec.ts_event
            if start_ns and ts < start_ns:
                continue
            if end_ns and ts >= end_ns:
                break

            action = getattr(rec, "action", "")
            feed = _ts(rec.ts_event)
            recv = _ts(getattr(rec, "ts_recv", rec.ts_event))
            curr = _levels_to_book(rec)

            if prev_book is None or action == "R":
                seq += 1
                out.write(json.dumps({
                    "kind": "snapshot", "symbol": symbol, "feedTimeUtc": feed,
                    "recvTimeUtc": recv, "sequence": seq,
                    "bids": [{"price": p, "size": s} for p, s in sorted(curr["Bid"].items(), reverse=True)],
                    "asks": [{"price": p, "size": s} for p, s in sorted(curr["Ask"].items())],
                }) + "\n")
                written += 1
            else:
                for ev in diff_book(prev_book, curr):
                    seq += 1
                    ev.update({"symbol": symbol, "feedTimeUtc": feed, "recvTimeUtc": recv, "sequence": seq})
                    out.write(json.dumps(ev) + "\n")
                    written += 1

            if action == "T":
                # MBP-10 trade records carry the resulting top-10 book in levels[],
                # so a trade record legitimately produces BOTH book-diff events (emitted
                # above) AND this trade event. Emission order is intentional: book diffs
                # first, then the trade, sharing the same feedTimeUtc/recvTimeUtc.
                seq += 1
                bid = max(curr["Bid"]) if curr["Bid"] else 0.0
                ask = min(curr["Ask"]) if curr["Ask"] else 0.0
                out.write(json.dumps({
                    "kind": "trade", "symbol": symbol, "feedTimeUtc": feed, "recvTimeUtc": recv,
                    "sequence": seq, "price": round(rec.price * PRICE_SCALE, 6), "size": int(rec.size),
                    "aggressor": _aggressor(getattr(rec, "side", "N")), "bestBid": bid, "bestAsk": ask,
                }) + "\n")
                written += 1

            prev_book = curr

    if written == 0:
        print("WARNING: wrote 0 events — check --instrument-id and that --start/--end overlap the data window", file=sys.stderr)
    print(f"wrote {written} events to {out_path}", file=sys.stderr)


def _parse_iso_ns(s):
    if not s:
        return None
    return int(datetime.fromisoformat(s.replace("Z", "+00:00")).timestamp() * 1e9)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("input")
    ap.add_argument("--symbol", default="NQ")
    ap.add_argument("--out", required=True)
    ap.add_argument("--instrument-id", type=int, default=None)
    ap.add_argument("--start", default=None, help="UTC ISO, inclusive")
    ap.add_argument("--end", default=None, help="UTC ISO, exclusive")
    a = ap.parse_args()
    convert(a.input, a.out, a.symbol, a.instrument_id, _parse_iso_ns(a.start), _parse_iso_ns(a.end))


if __name__ == "__main__":
    main()
