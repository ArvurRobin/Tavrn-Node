-- Events can now belong to a Server. Without an account, they concern all its members. SQLite cannot make a column
-- optional later, so this is a new table with the old content.
CREATE TABLE new_event_log (
    event_id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    -- See EventKind.cs.
    kind INTEGER NOT NULL,
    account_id INTEGER REFERENCES accounts (account_id),
    server_number INTEGER REFERENCES servers (server_number) ON DELETE CASCADE,
    -- The part of the Server that has changed, for example the number of a member. The kind defines the meaning.
    item_id INTEGER,
    CHECK (account_id IS NOT NULL OR server_number IS NOT NULL)
) STRICT;

INSERT INTO new_event_log (event_id, kind, account_id) SELECT event_id, kind, account_id FROM event_log;

-- The numbers must go on where they were, also if the list is empty at the moment.
DELETE FROM sqlite_sequence WHERE name = 'new_event_log';
INSERT INTO sqlite_sequence (name, seq) SELECT 'new_event_log', seq FROM sqlite_sequence WHERE name = 'event_log';

DROP TABLE event_log;
ALTER TABLE new_event_log RENAME TO event_log;

CREATE INDEX event_log_by_account ON event_log (account_id) WHERE account_id IS NOT NULL;
CREATE INDEX event_log_by_server ON event_log (server_number);
