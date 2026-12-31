-- 1 while a Node Admin still has to approve the account. Nobody can log in with it until then.
ALTER TABLE accounts ADD COLUMN is_waiting INTEGER NOT NULL DEFAULT 0 CHECK (is_waiting IN (0, 1));

-- Invitations to get an account on the Node, each for one person. Used and expired ones are deleted.
-- With a username, it is an account that a Node Admin created: the name is taken, and its owner adds the password and
-- the second factor.
CREATE TABLE node_invites (
    code_hash BLOB NOT NULL PRIMARY KEY,
    username TEXT COLLATE NOCASE UNIQUE,
    expires_at INTEGER NOT NULL
) STRICT, WITHOUT ROWID;
