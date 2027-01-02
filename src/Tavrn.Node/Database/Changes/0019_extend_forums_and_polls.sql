-- Threads only exist in forums now, where each of them is a post. The messages of all others move into their channel,
-- so that nothing that someone has written is lost.
CREATE TEMP TABLE old_threads AS
SELECT server_number, thread_id FROM threads JOIN channels USING (server_number, channel_id) WHERE kind <> 3;

UPDATE messages SET thread_id = 0
WHERE thread_id <> 0 AND (server_number, thread_id) IN (SELECT server_number, thread_id FROM old_threads);

UPDATE mentions SET thread_id = 0
WHERE thread_id <> 0 AND (server_number, thread_id) IN (SELECT server_number, thread_id FROM old_threads);

DELETE FROM read_markers
WHERE thread_id <> 0 AND (server_number, thread_id) IN (SELECT server_number, thread_id FROM old_threads);

DELETE FROM threads WHERE (server_number, thread_id) IN (SELECT server_number, thread_id FROM old_threads);

DROP TABLE old_threads;

CREATE TRIGGER threads_need_a_forum BEFORE INSERT ON threads
WHEN NOT EXISTS (
    SELECT 1 FROM channels
    WHERE server_number = new.server_number AND channel_id = new.channel_id AND kind = 3)
BEGIN
    SELECT RAISE(ABORT, 'Only forums have threads.');
END;

ALTER TABLE threads ADD COLUMN is_pinned INTEGER NOT NULL DEFAULT 0 CHECK (is_pinned IN (0, 1));

-- See ClosedBy in thread.proto.
ALTER TABLE threads ADD COLUMN closed_by INTEGER NOT NULL DEFAULT 0 CHECK (closed_by IN (0, 1, 2));

-- The message of a text channel from which the post was created. It can be gone by now.
ALTER TABLE threads ADD COLUMN source_message_id INTEGER;

CREATE UNIQUE INDEX threads_by_source ON threads (server_number, source_message_id, channel_id)
WHERE source_message_id IS NOT NULL;

-- The pinned posts come first in both orders.
DROP INDEX threads_by_activity;
CREATE INDEX threads_by_activity ON threads (server_number, channel_id, is_pinned, last_message_id);
CREATE INDEX threads_by_age ON threads (server_number, channel_id, is_pinned, message_id);

-- The words in the titles of posts, in the same form as those of the messages, see change 14. An entry has the number
-- of the first message. A post has none for a moment, while it is being created.
CREATE VIEW title_search_content AS
SELECT message_id, name AS text, 's' || server_number || ' c' || channel_id AS place FROM threads
WHERE message_id <> 0 AND name <> '';

CREATE VIRTUAL TABLE title_search USING fts5 (
    text,
    place,
    content = 'title_search_content',
    content_rowid = 'message_id',
    columnsize = 0,
    tokenize = 'unicode61 remove_diacritics 2'
);

INSERT INTO title_search (title_search, rank) VALUES ('secure-delete', 1);
INSERT INTO title_search (title_search) VALUES ('rebuild');

CREATE TRIGGER old_titles_leave_search AFTER UPDATE OF name, message_id ON threads
WHEN old.message_id <> 0 AND old.name <> ''
BEGIN
    INSERT INTO title_search (title_search, rowid, text, place)
    VALUES ('delete', old.message_id, old.name, 's' || old.server_number || ' c' || old.channel_id);
END;

CREATE TRIGGER new_titles_are_searchable AFTER UPDATE OF name, message_id ON threads
WHEN new.message_id <> 0 AND new.name <> ''
BEGIN
    INSERT INTO title_search (rowid, text, place)
    VALUES (new.message_id, new.name, 's' || new.server_number || ' c' || new.channel_id);
END;

-- Titles of deleted posts that the search still has to forget. That takes about as long as for a message, and a deleted
-- forum can have thousands of them, so it happens in small steps together with the messages. Nobody finds them
-- meanwhile, because the search also looks at the posts themselves.
CREATE TABLE removed_titles (
    message_id INTEGER NOT NULL PRIMARY KEY,
    text TEXT NOT NULL,
    place TEXT NOT NULL
) STRICT;

CREATE TRIGGER titles_of_deleted_posts_are_noted AFTER DELETE ON threads
WHEN old.message_id <> 0 AND old.name <> ''
BEGIN
    INSERT INTO removed_titles (message_id, text, place)
    VALUES (old.message_id, old.name, 's' || old.server_number || ' c' || old.channel_id);
END;

-- Whether everyone can see who has voted for what. Whoever has voted so far was told that nobody can.
ALTER TABLE polls ADD COLUMN shows_voters INTEGER NOT NULL DEFAULT 0 CHECK (shows_voters IN (0, 1));
