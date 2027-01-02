-- Forums are channels of kind 3, see channel.proto. They hold only posts, and each post is a thread. Its message_id
-- names the first message, which lies inside the thread, while that of any other thread lies in the channel.

-- The newest message of a thread, or 0. It is stored, so that a forum can be sorted without looking at all messages.
ALTER TABLE threads ADD COLUMN last_message_id INTEGER NOT NULL DEFAULT 0;

UPDATE threads SET last_message_id = COALESCE((
    SELECT MAX(messages.message_id) FROM messages
    WHERE messages.server_number = threads.server_number AND messages.channel_id = threads.channel_id
        AND messages.thread_id = threads.thread_id), 0);

CREATE INDEX threads_by_activity ON threads (server_number, channel_id, last_message_id);

CREATE TRIGGER messages_move_threads AFTER INSERT ON messages WHEN new.thread_id <> 0
BEGIN
    UPDATE threads SET last_message_id = new.message_id
    WHERE server_number = new.server_number AND thread_id = new.thread_id;
END;

-- What the posts of a forum can be marked with.
CREATE TABLE forum_tags (
    server_number INTEGER NOT NULL,
    tag_id INTEGER NOT NULL,
    channel_id INTEGER NOT NULL,
    name TEXT NOT NULL,
    position INTEGER NOT NULL,
    PRIMARY KEY (server_number, tag_id),
    FOREIGN KEY (server_number, channel_id) REFERENCES channels (server_number, channel_id) ON DELETE CASCADE
) STRICT, WITHOUT ROWID;

CREATE INDEX forum_tags_by_channel ON forum_tags (server_number, channel_id, position);

CREATE TABLE post_tags (
    server_number INTEGER NOT NULL,
    thread_id INTEGER NOT NULL,
    tag_id INTEGER NOT NULL,
    PRIMARY KEY (server_number, thread_id, tag_id),
    FOREIGN KEY (server_number, thread_id) REFERENCES threads (server_number, thread_id) ON DELETE CASCADE,
    FOREIGN KEY (server_number, tag_id) REFERENCES forum_tags (server_number, tag_id) ON DELETE CASCADE
) STRICT, WITHOUT ROWID;

CREATE INDEX post_tags_by_tag ON post_tags (server_number, tag_id);

-- The pictures of channels, at most one each. Who has set one is only in the log. An upload for one has neither a
-- channel nor a kind of item: its item_kind is 0.
CREATE TABLE channel_thumbnails (
    thumbnail_id INTEGER NOT NULL PRIMARY KEY,
    server_number INTEGER NOT NULL,
    channel_id INTEGER NOT NULL,
    size INTEGER NOT NULL,
    file_number INTEGER NOT NULL REFERENCES files (file_number),
    media_type INTEGER NOT NULL,
    FOREIGN KEY (server_number, channel_id) REFERENCES channels (server_number, channel_id) ON DELETE CASCADE
) STRICT;

CREATE UNIQUE INDEX thumbnails_by_channel ON channel_thumbnails (server_number, channel_id);
CREATE INDEX thumbnails_by_file ON channel_thumbnails (file_number);

CREATE TRIGGER thumbnails_take_storage AFTER INSERT ON channel_thumbnails
BEGIN
    UPDATE servers SET stored_bytes = stored_bytes + new.size WHERE server_number = new.server_number;
    UPDATE files SET use_count = use_count + 1 WHERE file_number = new.file_number;
END;

CREATE TRIGGER thumbnails_give_back AFTER DELETE ON channel_thumbnails
BEGIN
    UPDATE servers SET stored_bytes = stored_bytes - old.size WHERE server_number = old.server_number;
    UPDATE files SET use_count = use_count - 1 WHERE file_number = old.file_number;
END;

-- For restored backups, see change 16. The thumbnail of a deleted channel goes with it and needs no entry.
CREATE TRIGGER deleted_thumbnails_are_noted AFTER DELETE ON channel_thumbnails
WHEN EXISTS (SELECT 1 FROM channels WHERE server_number = old.server_number AND channel_id = old.channel_id)
BEGIN
    INSERT INTO deletions (kind, server_number, item_id) VALUES (10, old.server_number, old.thumbnail_id);
END;
