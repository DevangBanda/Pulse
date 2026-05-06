-- Migration 003: extend signal_outcomes with full column set + add signal_tags
-- Existing columns (outcome_recorded_at_utc, outcome_label, etc.) are preserved so
-- SchemaShapeTests continue to pass. New columns are added via ALTER TABLE.
-- signal_tags is a new table. market_snapshots gains feed_time_utc / json_payload aliases.

-- signal_outcomes: add surrogate id + full trade-review columns
-- The table already exists from migration 001 with signal_id as PRIMARY KEY.
-- We add the new columns; the UNIQUE constraint on signal_id comes from the PK.
ALTER TABLE signal_outcomes ADD COLUMN id               TEXT;
ALTER TABLE signal_outcomes ADD COLUMN was_taken        INTEGER;
ALTER TABLE signal_outcomes ADD COLUMN result           TEXT;
ALTER TABLE signal_outcomes ADD COLUMN entry_price      REAL;
ALTER TABLE signal_outcomes ADD COLUMN exit_price       REAL;
ALTER TABLE signal_outcomes ADD COLUMN stop_price       REAL;
ALTER TABLE signal_outcomes ADD COLUMN target_price     REAL;
ALTER TABLE signal_outcomes ADD COLUMN mfe_ticks        INTEGER;
ALTER TABLE signal_outcomes ADD COLUMN mae_ticks        INTEGER;
ALTER TABLE signal_outcomes ADD COLUMN realized_r       REAL;
ALTER TABLE signal_outcomes ADD COLUMN max_possible_r   REAL;
ALTER TABLE signal_outcomes ADD COLUMN time_to_mfe_seconds     INTEGER;
ALTER TABLE signal_outcomes ADD COLUMN time_to_mae_seconds     INTEGER;
ALTER TABLE signal_outcomes ADD COLUMN time_to_target_seconds  INTEGER;
ALTER TABLE signal_outcomes ADD COLUMN time_to_stop_seconds    INTEGER;
ALTER TABLE signal_outcomes ADD COLUMN user_grade       TEXT;
ALTER TABLE signal_outcomes ADD COLUMN user_notes       TEXT;
ALTER TABLE signal_outcomes ADD COLUMN created_at_utc   TEXT;
ALTER TABLE signal_outcomes ADD COLUMN updated_at_utc   TEXT;

-- signal_tags: many tags per signal, deduplication via UNIQUE(signal_id, tag).
CREATE TABLE IF NOT EXISTS signal_tags (
    id              TEXT    PRIMARY KEY,
    signal_id       TEXT    NOT NULL REFERENCES trading_signals(id),
    tag             TEXT    NOT NULL,
    created_at_utc  TEXT    NOT NULL,
    UNIQUE (signal_id, tag)
);

CREATE INDEX IF NOT EXISTS ix_signal_tags_signal_id
    ON signal_tags (signal_id);

-- market_snapshots: add feed_time_utc and json_payload alongside existing columns
-- (captured_at_utc and payload_json are preserved for SchemaShapeTests).
ALTER TABLE market_snapshots ADD COLUMN symbol          TEXT NOT NULL DEFAULT '';
ALTER TABLE market_snapshots ADD COLUMN json_payload    TEXT NOT NULL DEFAULT '';
ALTER TABLE market_snapshots ADD COLUMN feed_time_utc   TEXT NOT NULL DEFAULT '';
ALTER TABLE market_snapshots ADD COLUMN created_at_utc  TEXT NOT NULL DEFAULT '';
