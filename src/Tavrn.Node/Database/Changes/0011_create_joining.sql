-- Invitations to a Server. Used and expired ones are deleted. Only a hash of the code is stored.
CREATE TABLE server_invites (
    server_number INTEGER NOT NULL REFERENCES servers (server_number) ON DELETE CASCADE,
    invite_id INTEGER NOT NULL,
    code_hash BLOB NOT NULL UNIQUE,
    created_by INTEGER NOT NULL REFERENCES accounts (account_id),
    expires_at INTEGER NOT NULL,
    -- Empty if any number of people can use it.
    uses_left INTEGER,
    PRIMARY KEY (server_number, invite_id)
) STRICT, WITHOUT ROWID;

CREATE INDEX server_invites_by_account ON server_invites (created_by);
CREATE INDEX server_invites_by_expiry ON server_invites (expires_at);

-- People who wait for an answer. Answered and old ones are deleted.
CREATE TABLE server_applications (
    server_number INTEGER NOT NULL REFERENCES servers (server_number) ON DELETE CASCADE,
    account_id INTEGER NOT NULL REFERENCES accounts (account_id),
    message TEXT NOT NULL,
    created_at INTEGER NOT NULL,
    PRIMARY KEY (server_number, account_id)
) STRICT, WITHOUT ROWID;

CREATE INDEX server_applications_by_account ON server_applications (account_id);
CREATE INDEX server_applications_by_time ON server_applications (created_at);

CREATE TABLE server_bans (
    server_number INTEGER NOT NULL REFERENCES servers (server_number) ON DELETE CASCADE,
    account_id INTEGER NOT NULL REFERENCES accounts (account_id),
    reason TEXT NOT NULL,
    banned_at INTEGER NOT NULL,
    PRIMARY KEY (server_number, account_id)
) STRICT, WITHOUT ROWID;

CREATE INDEX server_bans_by_account ON server_bans (account_id);

-- Not part of server_members, because leaving and joining again must not end a time-out.
CREATE TABLE server_time_outs (
    server_number INTEGER NOT NULL REFERENCES servers (server_number) ON DELETE CASCADE,
    account_id INTEGER NOT NULL REFERENCES accounts (account_id),
    reason TEXT NOT NULL,
    ends_at INTEGER NOT NULL,
    PRIMARY KEY (server_number, account_id)
) STRICT, WITHOUT ROWID;

CREATE INDEX server_time_outs_by_account ON server_time_outs (account_id);
CREATE INDEX server_time_outs_by_end ON server_time_outs (ends_at);
