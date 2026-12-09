-- Runs once, when the database volume is first created.
-- Extensions shipped with PostgreSQL (contrib); see docs/architecture.md §5.
CREATE EXTENSION IF NOT EXISTS citext;   -- case-insensitive email columns
CREATE EXTENSION IF NOT EXISTS pg_trgm;  -- fast ILIKE / similarity search on names
