-- 004_document_image_types.sql
-- Permit JPEG and PNG documents. Rebuild the documents table and its dependent chunk table
-- together so existing document and embedding data remains intact with foreign keys enabled.

CREATE TABLE documents_new (
	id               TEXT PRIMARY KEY,
	display_name     TEXT NOT NULL,
	file_type        TEXT NOT NULL CHECK (file_type IN ('txt','md','pdf','jpg','png')),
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
INSERT INTO documents_new SELECT * FROM documents;

CREATE TABLE document_chunks_new (
	id                  TEXT PRIMARY KEY,
	document_id         TEXT NOT NULL REFERENCES documents_new(id) ON DELETE CASCADE,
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
	CHECK (
		(embedding IS NULL AND embedding_dim IS NULL)
		OR (embedding IS NOT NULL AND embedding_dim IS NOT NULL AND length(embedding) = embedding_dim * 4)
	)
);
INSERT INTO document_chunks_new SELECT * FROM document_chunks;

DROP TABLE document_chunks;
DROP TABLE documents;
ALTER TABLE documents_new RENAME TO documents;
ALTER TABLE document_chunks_new RENAME TO document_chunks;

CREATE INDEX ix_documents_imported ON documents(imported_at DESC);
CREATE INDEX ix_document_chunks_model ON document_chunks(embedding_model_id);
