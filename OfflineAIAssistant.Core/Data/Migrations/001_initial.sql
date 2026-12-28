-- 001_initial.sql
-- Offline AI Assistant MVP schema (approved at planning gate 2).
-- Tables: licenses, installed_models, conversations, messages, documents.
-- document_chunks and memory_entries arrive in later migrations (Phase 10 and Phase 11).

CREATE TABLE licenses (
	id                      TEXT PRIMARY KEY,
	name                    TEXT NOT NULL,
	spdx_id                 TEXT,
	license_url             TEXT,
	commercial_use          TEXT NOT NULL DEFAULT 'unverified'
		CHECK (commercial_use IN ('allowed','restricted','prohibited','unverified')),
	attribution_required    INTEGER NOT NULL DEFAULT 0 CHECK (attribution_required IN (0,1)),
	terms_summary           TEXT,
	verified_at             TEXT,
	created_at              TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
	UNIQUE (name)
);

CREATE TABLE installed_models (
	id                TEXT PRIMARY KEY,
	license_id        TEXT NOT NULL REFERENCES licenses(id) ON DELETE RESTRICT,
	name              TEXT NOT NULL,
	display_name      TEXT NOT NULL,
	model_type        TEXT NOT NULL DEFAULT 'chat'
		CHECK (model_type IN ('chat','embedding','vision')),
	format            TEXT NOT NULL DEFAULT 'gguf' CHECK (format IN ('gguf')),
	quantization      TEXT,
	parameter_count   INTEGER,
	context_length    INTEGER CHECK (context_length IS NULL OR context_length > 0),
	file_name         TEXT NOT NULL,
	relative_path     TEXT NOT NULL,
	size_bytes        INTEGER NOT NULL CHECK (size_bytes > 0),
	downloaded_bytes  INTEGER NOT NULL DEFAULT 0 CHECK (downloaded_bytes >= 0),
	sha256            TEXT CHECK (sha256 IS NULL OR length(sha256) = 64),
	source_url        TEXT,
	status            TEXT NOT NULL DEFAULT 'downloading'
		CHECK (status IN ('downloading','verifying','installed','failed')),
	is_default        INTEGER NOT NULL DEFAULT 0 CHECK (is_default IN (0,1)),
	installed_at      TEXT,
	last_used_at      TEXT,
	created_at        TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
	UNIQUE (relative_path)
);
CREATE UNIQUE INDEX ux_installed_models_default
	ON installed_models(model_type) WHERE is_default = 1;
CREATE INDEX ix_installed_models_status ON installed_models(status);
CREATE INDEX ix_installed_models_license ON installed_models(license_id);

CREATE TABLE conversations (
	id          TEXT PRIMARY KEY,
	title       TEXT NOT NULL DEFAULT 'New conversation' CHECK (length(title) > 0),
	model_id    TEXT REFERENCES installed_models(id) ON DELETE SET NULL,
	created_at  TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
	updated_at  TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now'))
);
CREATE INDEX ix_conversations_updated ON conversations(updated_at DESC);

CREATE TABLE messages (
	id                   TEXT PRIMARY KEY,
	conversation_id      TEXT NOT NULL REFERENCES conversations(id) ON DELETE CASCADE,
	seq                  INTEGER NOT NULL CHECK (seq >= 0),
	role                 TEXT NOT NULL CHECK (role IN ('system','user','assistant')),
	content              TEXT NOT NULL,
	status               TEXT NOT NULL DEFAULT 'complete'
		CHECK (status IN ('complete','streaming','cancelled','error')),
	error_message        TEXT,
	model_id             TEXT REFERENCES installed_models(id) ON DELETE SET NULL,
	model_name_snapshot  TEXT,
	token_count          INTEGER CHECK (token_count IS NULL OR token_count >= 0),
	created_at           TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
	UNIQUE (conversation_id, seq)
);
CREATE INDEX ix_messages_model ON messages(model_id);

CREATE TABLE documents (
	id               TEXT PRIMARY KEY,
	display_name     TEXT NOT NULL,
	file_type        TEXT NOT NULL CHECK (file_type IN ('txt','md','pdf')),
	size_bytes       INTEGER NOT NULL CHECK (size_bytes >= 0),
	content_hash     TEXT NOT NULL CHECK (length(content_hash) = 64),
	original_path    TEXT NOT NULL,
	text_path        TEXT,
	char_count       INTEGER CHECK (char_count IS NULL OR char_count >= 0),
	page_count       INTEGER CHECK (page_count IS NULL OR page_count > 0),
	status           TEXT NOT NULL DEFAULT 'imported'
		CHECK (status IN ('imported','extracted','failed')),
	error_message    TEXT,
	imported_at      TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
	UNIQUE (content_hash)
);
CREATE INDEX ix_documents_imported ON documents(imported_at DESC);
