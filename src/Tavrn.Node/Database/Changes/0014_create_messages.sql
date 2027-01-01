-- The messages in all channels. Numbers rise, so a higher one is always newer.
--
-- The rules below the table refuse a message in a channel or thread of another Server. They are no foreign keys,
-- because deleting a channel would then have to delete all its messages in the same moment, and nothing else could be
-- saved meanwhile. They are deleted in small steps instead, see message_removals.
CREATE TABLE messages (
    message_id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    server_number INTEGER NOT NULL REFERENCES servers (server_number) ON DELETE CASCADE,
    channel_id INTEGER NOT NULL,
    -- 0 if it is in the channel itself.
    thread_id INTEGER NOT NULL,
    -- Empty if the message is deleted.
    author_id INTEGER REFERENCES accounts (account_id),
    sent_at INTEGER NOT NULL,
    edited_at INTEGER,
    -- Of a deleted message, only the place is left.
    text TEXT NOT NULL,
    is_deleted INTEGER NOT NULL DEFAULT 0 CHECK (is_deleted IN (0, 1)),
    reply_to_id INTEGER,
    pinned_at INTEGER,
    CHECK (is_deleted = 0 OR (text = '' AND author_id IS NULL))
) STRICT;

-- SQLite adds the message_id to both by itself.
CREATE INDEX messages_by_place ON messages (server_number, channel_id, thread_id);
CREATE INDEX messages_by_author ON messages (author_id, server_number) WHERE author_id IS NOT NULL;
CREATE INDEX messages_by_pin ON messages (server_number, channel_id, thread_id) WHERE pinned_at IS NOT NULL;

-- A thread belongs to a message in a channel, and whoever can read the channel can read it as well.
CREATE TABLE threads (
    server_number INTEGER NOT NULL,
    thread_id INTEGER NOT NULL,
    channel_id INTEGER NOT NULL,
    message_id INTEGER NOT NULL,
    name TEXT NOT NULL,
    created_by INTEGER NOT NULL REFERENCES accounts (account_id),
    PRIMARY KEY (server_number, thread_id),
    FOREIGN KEY (server_number, channel_id) REFERENCES channels (server_number, channel_id) ON DELETE CASCADE
) STRICT, WITHOUT ROWID;

CREATE UNIQUE INDEX threads_by_message ON threads (server_number, channel_id, message_id);
CREATE INDEX threads_by_creator ON threads (created_by);

CREATE TRIGGER messages_need_a_channel BEFORE INSERT ON messages
WHEN NOT EXISTS (
    SELECT 1 FROM channels WHERE server_number = new.server_number AND channel_id = new.channel_id)
BEGIN
    SELECT RAISE(ABORT, 'The channel does not belong to this Server.');
END;

CREATE TRIGGER messages_need_a_thread BEFORE INSERT ON messages
WHEN new.thread_id <> 0 AND NOT EXISTS (
    SELECT 1 FROM threads
    WHERE server_number = new.server_number AND thread_id = new.thread_id AND channel_id = new.channel_id)
BEGIN
    SELECT RAISE(ABORT, 'The thread does not belong to this channel.');
END;

-- The words of all messages. The index holds no second copy of the texts. It also contains the Server and the channel
-- as words of their own, such as "s12 c345", so that a search never has to look at the messages of other Servers.
CREATE VIEW message_search_content AS
SELECT message_id, text, 's' || server_number || ' c' || channel_id AS place FROM messages;

CREATE VIRTUAL TABLE message_search USING fts5 (
    text,
    place,
    content = 'message_search_content',
    content_rowid = 'message_id',
    columnsize = 0,
    tokenize = 'unicode61 remove_diacritics 2'
);

-- Overwrites the words of deleted messages, instead of only marking them as deleted.
INSERT INTO message_search (message_search, rank) VALUES ('secure-delete', 1);

CREATE TRIGGER messages_are_searchable AFTER INSERT ON messages WHEN new.text <> ''
BEGIN
    INSERT INTO message_search (rowid, text, place)
    VALUES (new.message_id, new.text, 's' || new.server_number || ' c' || new.channel_id);
END;

CREATE TRIGGER old_texts_leave_search AFTER UPDATE OF text ON messages WHEN old.text <> ''
BEGIN
    INSERT INTO message_search (message_search, rowid, text, place)
    VALUES ('delete', old.message_id, old.text, 's' || old.server_number || ' c' || old.channel_id);
END;

CREATE TRIGGER new_texts_are_searchable AFTER UPDATE OF text ON messages WHEN new.text <> ''
BEGIN
    INSERT INTO message_search (rowid, text, place)
    VALUES (new.message_id, new.text, 's' || new.server_number || ' c' || new.channel_id);
END;

CREATE TRIGGER deleted_messages_leave_search AFTER DELETE ON messages WHEN old.text <> ''
BEGIN
    INSERT INTO message_search (message_search, rowid, text, place)
    VALUES ('delete', old.message_id, old.text, 's' || old.server_number || ' c' || old.channel_id);
END;

-- What belongs to a message disappears with it. The Server is named again, so that every query can name it.
CREATE TABLE reactions (
    message_id INTEGER NOT NULL REFERENCES messages (message_id) ON DELETE CASCADE,
    emoji TEXT NOT NULL,
    account_id INTEGER NOT NULL REFERENCES accounts (account_id),
    server_number INTEGER NOT NULL,
    PRIMARY KEY (message_id, emoji, account_id)
) STRICT, WITHOUT ROWID;

CREATE INDEX reactions_by_account ON reactions (account_id, server_number);

-- Who is mentioned. It only serves to count the unread mentions.
CREATE TABLE mentions (
    message_id INTEGER NOT NULL REFERENCES messages (message_id) ON DELETE CASCADE,
    -- See MentionKind.cs.
    target_kind INTEGER NOT NULL,
    target_id INTEGER NOT NULL,
    server_number INTEGER NOT NULL,
    channel_id INTEGER NOT NULL,
    thread_id INTEGER NOT NULL,
    PRIMARY KEY (message_id, target_kind, target_id)
) STRICT, WITHOUT ROWID;

CREATE INDEX mentions_by_place ON mentions (server_number, channel_id, thread_id, message_id);

CREATE TABLE polls (
    message_id INTEGER NOT NULL PRIMARY KEY REFERENCES messages (message_id) ON DELETE CASCADE,
    server_number INTEGER NOT NULL,
    allows_several INTEGER NOT NULL CHECK (allows_several IN (0, 1)),
    -- Empty if it stays open until someone closes it.
    ends_at INTEGER
) STRICT;

CREATE TABLE poll_options (
    message_id INTEGER NOT NULL REFERENCES polls (message_id) ON DELETE CASCADE,
    option_number INTEGER NOT NULL,
    server_number INTEGER NOT NULL,
    text TEXT NOT NULL,
    PRIMARY KEY (message_id, option_number)
) STRICT, WITHOUT ROWID;

CREATE TABLE poll_votes (
    message_id INTEGER NOT NULL REFERENCES polls (message_id) ON DELETE CASCADE,
    option_number INTEGER NOT NULL,
    account_id INTEGER NOT NULL REFERENCES accounts (account_id),
    server_number INTEGER NOT NULL,
    PRIMARY KEY (message_id, option_number, account_id)
) STRICT, WITHOUT ROWID;

CREATE INDEX poll_votes_by_account ON poll_votes (account_id, server_number);

-- How far each member has read. An entry without a channel counts for the whole Server.
CREATE TABLE read_markers (
    server_number INTEGER NOT NULL,
    account_id INTEGER NOT NULL,
    channel_id INTEGER NOT NULL,
    thread_id INTEGER NOT NULL,
    message_id INTEGER NOT NULL,
    PRIMARY KEY (server_number, account_id, channel_id, thread_id),
    FOREIGN KEY (server_number, account_id) REFERENCES server_members (server_number, account_id) ON DELETE CASCADE
) STRICT, WITHOUT ROWID;

-- Messages that are still to be deleted, in small steps. Each entry names a channel, a thread or an author.
CREATE TABLE message_removals (
    removal_id INTEGER NOT NULL PRIMARY KEY,
    -- Empty if it is about an author on all Servers.
    server_number INTEGER REFERENCES servers (server_number) ON DELETE CASCADE,
    channel_id INTEGER,
    thread_id INTEGER,
    account_id INTEGER REFERENCES accounts (account_id),
    -- Newer messages stay, because the author may have come back.
    last_message_id INTEGER NOT NULL
) STRICT;

CREATE INDEX message_removals_by_server ON message_removals (server_number);
CREATE INDEX message_removals_by_account ON message_removals (account_id) WHERE account_id IS NOT NULL;

-- Whether the account looks offline to others.
ALTER TABLE accounts ADD COLUMN hides_online_status INTEGER NOT NULL DEFAULT 0 CHECK (hides_online_status IN (0, 1));
