-- What people have uploaded. The content lies in the folder "files", named by its hash, so the same content is stored
-- only once on the whole Node. It is deleted as soon as nothing uses it any more, which the rules below count.
CREATE TABLE files (
    file_number INTEGER NOT NULL PRIMARY KEY,
    -- SHA-256 of the content.
    hash BLOB NOT NULL UNIQUE,
    size INTEGER NOT NULL,
    use_count INTEGER NOT NULL DEFAULT 0
) STRICT;

CREATE INDEX unused_files ON files (file_number) WHERE use_count = 0;

-- Files on their way to the Node, and those that no message uses yet. They are deleted after a day.
CREATE TABLE uploads (
    upload_id INTEGER NOT NULL PRIMARY KEY,
    server_number INTEGER NOT NULL REFERENCES servers (server_number) ON DELETE CASCADE,
    account_id INTEGER NOT NULL REFERENCES accounts (account_id),
    -- What it is for: a message in this channel, or an item of this kind, see ItemKind in repository.proto.
    channel_id INTEGER,
    item_kind INTEGER,
    name TEXT NOT NULL,
    -- As announced, so that it already counts for the storage before it has arrived.
    size INTEGER NOT NULL,
    started_at INTEGER NOT NULL,
    -- Empty until everything has arrived. The rest is known from then on, see MediaType.cs.
    file_number INTEGER REFERENCES files (file_number),
    media_type INTEGER NOT NULL DEFAULT 0,
    width INTEGER NOT NULL DEFAULT 0,
    height INTEGER NOT NULL DEFAULT 0,
    CHECK ((channel_id IS NULL) <> (item_kind IS NULL))
) STRICT;

CREATE INDEX uploads_by_account ON uploads (server_number, account_id);
CREATE INDEX uploads_of_account ON uploads (account_id);
CREATE INDEX uploads_by_time ON uploads (started_at);
CREATE INDEX uploads_by_file ON uploads (file_number) WHERE file_number IS NOT NULL;
CREATE INDEX unfinished_uploads ON uploads (size) WHERE file_number IS NULL;

-- The files of messages. An upload keeps its ID when it becomes one.
CREATE TABLE attachments (
    file_id INTEGER NOT NULL PRIMARY KEY,
    message_id INTEGER NOT NULL REFERENCES messages (message_id) ON DELETE CASCADE,
    server_number INTEGER NOT NULL,
    position INTEGER NOT NULL,
    name TEXT NOT NULL,
    size INTEGER NOT NULL,
    file_number INTEGER NOT NULL REFERENCES files (file_number),
    media_type INTEGER NOT NULL,
    width INTEGER NOT NULL,
    height INTEGER NOT NULL
) STRICT;

CREATE UNIQUE INDEX attachments_by_message ON attachments (message_id, position);
CREATE INDEX attachments_by_server ON attachments (server_number, file_id);
CREATE INDEX attachments_by_file ON attachments (file_number);

-- Stickers, GIFs and custom emojis.
CREATE TABLE repository_items (
    item_id INTEGER NOT NULL PRIMARY KEY,
    server_number INTEGER NOT NULL REFERENCES servers (server_number) ON DELETE CASCADE,
    kind INTEGER NOT NULL,
    name TEXT NOT NULL COLLATE NOCASE,
    added_by INTEGER NOT NULL REFERENCES accounts (account_id),
    added_at INTEGER NOT NULL,
    size INTEGER NOT NULL,
    file_number INTEGER NOT NULL REFERENCES files (file_number),
    media_type INTEGER NOT NULL,
    width INTEGER NOT NULL,
    height INTEGER NOT NULL
) STRICT;

CREATE UNIQUE INDEX items_by_name ON repository_items (server_number, kind, name);
CREATE INDEX items_by_kind ON repository_items (server_number, kind, item_id);
CREATE INDEX items_by_adder ON repository_items (added_by, server_number);
CREATE INDEX items_by_file ON repository_items (file_number);

-- Items of other Servers that someone has used on this one.
CREATE TABLE foreign_items (
    server_number INTEGER NOT NULL REFERENCES servers (server_number) ON DELETE CASCADE,
    item_id INTEGER NOT NULL REFERENCES repository_items (item_id) ON DELETE CASCADE,
    -- Whether the moderators of this Server do not want to see it.
    is_hidden INTEGER NOT NULL DEFAULT 0 CHECK (is_hidden IN (0, 1)),
    PRIMARY KEY (server_number, item_id)
) STRICT, WITHOUT ROWID;

CREATE INDEX foreign_items_by_item ON foreign_items (item_id);

-- So that reading a message without files needs no look into the other tables.
ALTER TABLE messages ADD COLUMN attachment_count INTEGER NOT NULL DEFAULT 0;

-- The sticker or GIF. The number stays when the item is deleted, because apps then show a placeholder.
ALTER TABLE messages ADD COLUMN item_id INTEGER;

-- How much storage the files of a Server take, also those that are still being uploaded.
ALTER TABLE servers ADD COLUMN stored_bytes INTEGER NOT NULL DEFAULT 0;

CREATE TRIGGER uploads_take_storage AFTER INSERT ON uploads
BEGIN
    UPDATE servers SET stored_bytes = stored_bytes + new.size WHERE server_number = new.server_number;
END;

CREATE TRIGGER finished_uploads_use_files AFTER UPDATE OF file_number ON uploads
BEGIN
    UPDATE files SET use_count = use_count + 1 WHERE file_number = new.file_number;
END;

CREATE TRIGGER uploads_give_back AFTER DELETE ON uploads
BEGIN
    UPDATE servers SET stored_bytes = stored_bytes - old.size WHERE server_number = old.server_number;
    UPDATE files SET use_count = use_count - 1 WHERE file_number = old.file_number;
END;

CREATE TRIGGER attachments_take_storage AFTER INSERT ON attachments
BEGIN
    UPDATE servers SET stored_bytes = stored_bytes + new.size WHERE server_number = new.server_number;
    UPDATE files SET use_count = use_count + 1 WHERE file_number = new.file_number;
END;

CREATE TRIGGER attachments_give_back AFTER DELETE ON attachments
BEGIN
    UPDATE servers SET stored_bytes = stored_bytes - old.size WHERE server_number = old.server_number;
    UPDATE files SET use_count = use_count - 1 WHERE file_number = old.file_number;
END;

CREATE TRIGGER items_take_storage AFTER INSERT ON repository_items
BEGIN
    UPDATE servers SET stored_bytes = stored_bytes + new.size WHERE server_number = new.server_number;
    UPDATE files SET use_count = use_count + 1 WHERE file_number = new.file_number;
END;

CREATE TRIGGER items_give_back AFTER DELETE ON repository_items
BEGIN
    UPDATE servers SET stored_bytes = stored_bytes - old.size WHERE server_number = old.server_number;
    UPDATE files SET use_count = use_count - 1 WHERE file_number = old.file_number;
END;

-- For restored backups, see change 16. The items of a deleted Server go with it and need no entries.
CREATE TRIGGER deleted_items_are_noted AFTER DELETE ON repository_items
WHEN EXISTS (SELECT 1 FROM servers WHERE server_number = old.server_number)
BEGIN
    INSERT INTO deletions (kind, server_number, item_id) VALUES (9, old.server_number, old.item_id);
END;
