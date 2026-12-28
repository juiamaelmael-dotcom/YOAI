-- 003_memory_entries.sql
-- Phase 11 (memory): short facts the user asked the assistant to remember.
--   global       = available in every conversation, kept when a conversation is deleted
--   conversation = belongs to one conversation and is deleted with it
-- A future 'project' scope needs a table rebuild migration (SQLite cannot change a CHECK).

CREATE TABLE memory_entries (
	id               TEXT PRIMARY KEY,
	scope            TEXT NOT NULL CHECK (scope IN ('global', 'conversation')),
	conversation_id  TEXT REFERENCES conversations(id) ON DELETE CASCADE,
	content          TEXT NOT NULL CHECK (length(content) > 0 AND length(content) <= 500),
	content_hash     TEXT NOT NULL CHECK (length(content_hash) = 64),
	source           TEXT NOT NULL DEFAULT 'user' CHECK (source IN ('user', 'assistant')),
	is_enabled       INTEGER NOT NULL DEFAULT 1 CHECK (is_enabled IN (0, 1)),
	created_at       TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
	updated_at       TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
	-- The scope and the conversation always go together.
	CHECK (
		(scope = 'global' AND conversation_id IS NULL)
		OR (scope = 'conversation' AND conversation_id IS NOT NULL)
	)
);

-- The same fact cannot be stored twice in the same place (global, or one conversation).
CREATE UNIQUE INDEX ux_memory_entries_dedupe ON memory_entries(scope, COALESCE(conversation_id, ''), content_hash);
CREATE INDEX ix_memory_entries_conversation ON memory_entries(conversation_id);
