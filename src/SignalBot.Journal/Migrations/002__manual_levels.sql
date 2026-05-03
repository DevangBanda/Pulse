-- Migration 002: manual_levels table
-- Stores manually entered GEX/options levels for signal proximity detection.
-- valid_until_utc NULL means active; soft-delete sets it to a timestamp.

CREATE TABLE IF NOT EXISTS manual_levels (
    id              TEXT    PRIMARY KEY,
    source          TEXT    NOT NULL DEFAULT 'manual',
    source_symbol   TEXT    NOT NULL,
    trade_symbol    TEXT    NOT NULL,
    level_price     REAL    NOT NULL,
    level_type      TEXT    NOT NULL,
    bias            TEXT    NOT NULL,
    strength        INTEGER NOT NULL,
    notes           TEXT,
    valid_from_utc  TEXT    NOT NULL,
    valid_until_utc TEXT,
    created_at_utc  TEXT    NOT NULL,
    updated_at_utc  TEXT
);

CREATE INDEX IF NOT EXISTS ix_manual_levels_trade_symbol
    ON manual_levels (trade_symbol);

CREATE INDEX IF NOT EXISTS ix_manual_levels_active
    ON manual_levels (trade_symbol, valid_until_utc)
    WHERE valid_until_utc IS NULL;
