-- The address to which the invitation was sent, so that Node Admins recognise it. It is deleted with the invitation.
ALTER TABLE node_invites ADD COLUMN email TEXT;

-- Only if the owner gave one and confirmed it with a code from an email.
ALTER TABLE accounts ADD COLUMN email TEXT;

-- Set while a Node Admin has suspended the account. Nobody can log in with it then, and its owner sees the reason.
ALTER TABLE accounts ADD COLUMN suspended_at INTEGER;
ALTER TABLE accounts ADD COLUMN suspension_reason TEXT;

-- One entry per account whose login a Node Admin has reset. The code allows its owner to set a new password and a new
-- second factor. Used and expired ones are deleted.
CREATE TABLE login_resets (
    account_id INTEGER NOT NULL PRIMARY KEY REFERENCES accounts (account_id),
    code_hash BLOB NOT NULL UNIQUE,
    expires_at INTEGER NOT NULL
) STRICT;
