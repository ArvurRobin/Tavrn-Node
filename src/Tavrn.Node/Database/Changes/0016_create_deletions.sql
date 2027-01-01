-- What was deleted, so that it can be deleted again after an older backup is restored. Only numbers, no content. A copy
-- lies next to the backups. An entry is removed once no backup is left that could still contain the thing.
--
-- The rules below write most entries by themselves, so that no code can forget it. Only single messages are noted by
-- MessageStore.Delete, because the messages of a deleted channel or author would otherwise all get an entry.
CREATE TABLE deletions (
    deletion_id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    -- See DeletionKind.cs, which also says what the other columns mean.
    kind INTEGER NOT NULL,
    server_number INTEGER,
    item_id INTEGER,
    account_id INTEGER,
    happened_at INTEGER,
    flag INTEGER NOT NULL DEFAULT 0 CHECK (flag IN (0, 1)),
    noted_at INTEGER NOT NULL DEFAULT (unixepoch() * 1000)
) STRICT;

-- Channels, threads, and the messages of someone who has left.
CREATE TRIGGER removals_are_noted AFTER INSERT ON message_removals
BEGIN
    INSERT INTO deletions (kind, server_number, item_id, account_id)
    VALUES (
        CASE WHEN new.channel_id IS NOT NULL THEN 2 WHEN new.thread_id IS NOT NULL THEN 3 ELSE 4 END,
        new.server_number,
        COALESCE(new.channel_id, new.thread_id, new.last_message_id),
        new.account_id);
END;

-- Also when a Server comes back from the archive. The time is empty then.
CREATE TRIGGER deleted_servers_are_noted AFTER UPDATE OF deleted_at ON servers
WHEN old.deleted_at IS NOT new.deleted_at
BEGIN
    INSERT INTO deletions (kind, server_number, happened_at, flag)
    VALUES (5, new.server_number, new.deleted_at, new.is_deleted_by_node_admin);
END;

-- Not a deletion, but whoever hands over a Server can delete the account afterwards. Without this, a restored backup
-- would give the Server back to an account that is about to be deleted.
CREATE TRIGGER new_owners_are_noted AFTER UPDATE OF owner_id ON servers WHEN old.owner_id <> new.owner_id
BEGIN
    INSERT INTO deletions (kind, server_number, account_id) VALUES (6, new.server_number, new.owner_id);
END;

-- Not when an account is emptied, because it was noted when it came into the archive.
CREATE TRIGGER deleted_accounts_are_noted AFTER UPDATE OF deleted_at ON accounts
WHEN old.deleted_at IS NOT new.deleted_at AND new.username IS NOT NULL
BEGIN
    INSERT INTO deletions (kind, account_id, happened_at, flag)
    VALUES (7, new.account_id, new.deleted_at, new.deletes_messages);
END;

-- Someone whose sign-up was refused.
CREATE TRIGGER refused_accounts_are_noted AFTER DELETE ON accounts
BEGIN
    INSERT INTO deletions (kind, account_id) VALUES (8, old.account_id);
END;
