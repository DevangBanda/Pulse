-- Migration 001: initial schema
-- Matches signal_outcomes, trading_signals, market_snapshots from Foundation §canonical

CREATE TABLE IF NOT EXISTS schema_version (
    version     INTEGER PRIMARY KEY,
    applied_at  TEXT    NOT NULL
);

CREATE TABLE IF NOT EXISTS trading_signals (
    id                  TEXT    PRIMARY KEY,
    created_at_utc      TEXT    NOT NULL,
    symbol              TEXT    NOT NULL,
    direction           TEXT    NOT NULL,
    setup_type          TEXT    NOT NULL,
    level_id            TEXT    NOT NULL,
    level_price         REAL    NOT NULL,
    score               REAL    NOT NULL,
    features_json       TEXT    NOT NULL,
    alert_text          TEXT    NOT NULL,
    session_date        TEXT    NOT NULL
);

CREATE INDEX IF NOT EXISTS ix_trading_signals_symbol_created
    ON trading_signals (symbol, created_at_utc);

CREATE INDEX IF NOT EXISTS ix_trading_signals_session_date
    ON trading_signals (session_date);

CREATE TABLE IF NOT EXISTS signal_outcomes (
    signal_id               TEXT    PRIMARY KEY REFERENCES trading_signals(id),
    outcome_recorded_at_utc TEXT,
    max_favorable_ticks     INTEGER,
    max_adverse_ticks       INTEGER,
    outcome_label           TEXT,
    notes                   TEXT
);

CREATE TABLE IF NOT EXISTS market_snapshots (
    id          TEXT    PRIMARY KEY,
    signal_id   TEXT    NOT NULL REFERENCES trading_signals(id),
    snapshot_type TEXT  NOT NULL,
    captured_at_utc TEXT NOT NULL,
    payload_json TEXT  NOT NULL
);

CREATE INDEX IF NOT EXISTS ix_market_snapshots_signal_id
    ON market_snapshots (signal_id);
