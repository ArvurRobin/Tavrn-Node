-- Earlier usernames, which nobody else can take for a while. Whoever types one is led to the account that had it.
CREATE TABLE reserved_usernames (
    username TEXT COLLATE NOCASE NOT NULL PRIMARY KEY,
    account_id INTEGER NOT NULL REFERENCES accounts (account_id),
    expires_at INTEGER NOT NULL
) STRICT, WITHOUT ROWID;

CREATE INDEX reserved_usernames_by_account ON reserved_usernames (account_id);

-- Set while a deleted account is in the archive. Its owner can restore it until everything about it is removed.
ALTER TABLE accounts ADD COLUMN deleted_at INTEGER;

-- 1 if the owner wants the messages to be deleted together with the account.
ALTER TABLE accounts ADD COLUMN deletes_messages INTEGER NOT NULL DEFAULT 0 CHECK (deletes_messages IN (0, 1));

-- Only exact to the day. Accounts that nobody uses for a long time are deleted.
ALTER TABLE accounts ADD COLUMN last_used_at INTEGER NOT NULL DEFAULT 0;

UPDATE accounts SET last_used_at = MAX(
    created_at,
    COALESCE((SELECT MAX(last_used_at) FROM sessions WHERE sessions.account_id = accounts.account_id), 0));

-- When the owner of an unused account was told that it will be deleted. Emptied as soon as the account is used again.
ALTER TABLE accounts ADD COLUMN warned_at INTEGER;

CREATE INDEX accounts_by_deletion ON accounts (deleted_at) WHERE deleted_at IS NOT NULL;
CREATE INDEX accounts_by_last_use ON accounts (last_used_at) WHERE username IS NOT NULL;
