-- What has changed recently, so that an app can catch up after a lost connection. An entry only says what has changed and
-- never contains the change itself, so deleted text cannot come back through it. AUTOINCREMENT never gives out a number
-- twice, also after old entries were deleted.
CREATE TABLE event_log (
    event_id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    -- See EventKind.cs.
    kind INTEGER NOT NULL,
    account_id INTEGER NOT NULL REFERENCES accounts (account_id)
) STRICT;

CREATE INDEX event_log_by_account ON event_log (account_id);

-- How far the list above was on each day. This tells which entries are too old, so that the entries themselves do not
-- need a time, which would show when people were active.
CREATE TABLE event_marks (
    marked_at INTEGER NOT NULL PRIMARY KEY,
    event_id INTEGER NOT NULL
) STRICT;

-- Changes that apps have asked for, so that a request repeated after a lost connection does not change anything twice.
CREATE TABLE handled_actions (
    account_id INTEGER NOT NULL REFERENCES accounts (account_id),
    action_id BLOB NOT NULL,
    -- What came out of it. The kind of request defines the meaning.
    outcome INTEGER NOT NULL,
    handled_at INTEGER NOT NULL,
    PRIMARY KEY (account_id, action_id)
) STRICT, WITHOUT ROWID;

CREATE INDEX handled_actions_by_time ON handled_actions (handled_at);
