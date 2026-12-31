-- One entry per device on which someone is logged in. The key itself is only on the device, here is its hash.
-- session_id is a random number, with which the owner names one of the entries.
CREATE TABLE sessions (
    session_id INTEGER NOT NULL PRIMARY KEY,
    key_hash BLOB NOT NULL UNIQUE,
    account_id INTEGER NOT NULL REFERENCES accounts (account_id),
    device_name TEXT NOT NULL,
    created_at INTEGER NOT NULL,
    last_used_at INTEGER NOT NULL
) STRICT;

CREATE INDEX sessions_by_account ON sessions (account_id);
