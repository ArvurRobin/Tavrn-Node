-- One entry per person on the Node, used on all its Servers. Once an account is finally deleted, only its number
-- stays, so that it is never given out again. Everything else can therefore be empty.
CREATE TABLE accounts (
    account_id INTEGER NOT NULL PRIMARY KEY,
    username TEXT COLLATE NOCASE UNIQUE,
    password_hash BLOB,
    is_node_admin INTEGER NOT NULL CHECK (is_node_admin IN (0, 1)),
    created_at INTEGER NOT NULL
) STRICT;

-- The authenticator app of an account. The secret is encrypted with the key in the file secrets.key.
-- last_used_step stops a code from being used twice.
CREATE TABLE authenticators (
    account_id INTEGER NOT NULL PRIMARY KEY REFERENCES accounts (account_id),
    sealed_secret BLOB NOT NULL,
    last_used_step INTEGER NOT NULL
) STRICT;

-- Codes that replace a lost second factor, each for one use. A used code is deleted.
CREATE TABLE backup_codes (
    account_id INTEGER NOT NULL REFERENCES accounts (account_id),
    code_hash BLOB NOT NULL,
    PRIMARY KEY (account_id, code_hash)
) STRICT, WITHOUT ROWID;
