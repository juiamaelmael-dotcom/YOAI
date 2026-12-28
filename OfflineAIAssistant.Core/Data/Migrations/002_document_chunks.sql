-- 002_document_chunks.sql
-- Phase 10 (local RAG): the pieces ("chunks") a document is cut into, and their embeddings.
-- An embedding is a list of float32 numbers stored as a BLOB (4 bytes per number, vector length 1).
-- The embedding columns are empty until indexing has embedded the chunk, so indexing can be stopped and resumed.

CREATE TABLE document_chunks (
	id                  TEXT PRIMARY KEY,
	document_id         TEXT NOT NULL REFERENCES documents(id) ON DELETE CASCADE,
	chunk_index         INTEGER NOT NULL CHECK (chunk_index >= 0),
	content             TEXT NOT NULL CHECK (length(content) > 0),
	char_start          INTEGER NOT NULL CHECK (char_start >= 0),
	char_end            INTEGER NOT NULL,
	page_number         INTEGER CHECK (page_number IS NULL OR page_number > 0),
	token_count         INTEGER CHECK (token_count IS NULL OR token_count >= 0),
	embedding           BLOB,
	embedding_dim       INTEGER CHECK (embedding_dim IS NULL OR embedding_dim > 0),
	embedding_model_id  TEXT REFERENCES installed_models(id) ON DELETE SET NULL,
	created_at          TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ','now')),
	UNIQUE (document_id, chunk_index),
	CHECK (char_end > char_start),
	-- The vector and its length always go together, and the BLOB holds exactly embedding_dim float32 numbers.
	CHECK (
		(embedding IS NULL AND embedding_dim IS NULL)
		OR (embedding IS NOT NULL AND embedding_dim IS NOT NULL AND length(embedding) = embedding_dim * 4)
	)
);
CREATE INDEX ix_document_chunks_model ON document_chunks(embedding_model_id);
