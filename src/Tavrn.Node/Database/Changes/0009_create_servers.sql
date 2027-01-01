-- The Servers of this Node. Every table about a Server starts its key with server_number, and all of it disappears
-- together with the Server.
--
-- server_id is the public name for apps. The short server_number is only used inside the Node, because it is part of
-- every row. AUTOINCREMENT never gives out a number twice.
CREATE TABLE servers (
    server_number INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    server_id BLOB NOT NULL UNIQUE CHECK (length(server_id) = 16),
    name TEXT COLLATE NOCASE NOT NULL UNIQUE,
    display_name TEXT NOT NULL,
    rules TEXT NOT NULL DEFAULT '',
    -- See JoinMode in server.proto. 2 is "invite only".
    join_mode INTEGER NOT NULL,
    is_listed INTEGER NOT NULL CHECK (is_listed IN (0, 1)),
    owner_id INTEGER NOT NULL REFERENCES accounts (account_id),
    created_at INTEGER NOT NULL,

    -- Set while a Node Admin has closed the Server. The reason is for its Admins.
    suspended_at INTEGER,
    suspension_reason TEXT,

    -- Set while the deleted Server is in the archive. What a Node Admin has deleted, only a Node Admin can restore.
    deleted_at INTEGER,
    is_deleted_by_node_admin INTEGER NOT NULL DEFAULT 0 CHECK (is_deleted_by_node_admin IN (0, 1)),

    -- Rises with everything that changes what someone may do on the Server, see Permissions.cs.
    access_version INTEGER NOT NULL DEFAULT 1,

    CHECK (is_listed = 1 OR join_mode = 2)
) STRICT;

CREATE INDEX servers_by_owner ON servers (owner_id);
CREATE INDEX servers_by_deletion ON servers (deleted_at) WHERE deleted_at IS NOT NULL;

-- Roles in their order: a higher rank stands above a lower one. IDs are random, here and for all other parts of a
-- Server, so that they are never the same on two Servers.
CREATE TABLE roles (
    server_number INTEGER NOT NULL REFERENCES servers (server_number) ON DELETE CASCADE,
    role_id INTEGER NOT NULL,
    -- See RoleKind in role.proto.
    kind INTEGER NOT NULL,
    -- Empty for the built-in roles.
    name TEXT COLLATE NOCASE NOT NULL,
    rank INTEGER NOT NULL,
    PRIMARY KEY (server_number, role_id)
) STRICT, WITHOUT ROWID;

CREATE TABLE groups (
    server_number INTEGER NOT NULL REFERENCES servers (server_number) ON DELETE CASCADE,
    group_id INTEGER NOT NULL,
    name TEXT COLLATE NOCASE NOT NULL,
    PRIMARY KEY (server_number, group_id)
) STRICT, WITHOUT ROWID;

-- What a role or a group may do on the whole Server. Permissions without an entry are on their lowest level.
CREATE TABLE role_levels (
    server_number INTEGER NOT NULL,
    role_id INTEGER NOT NULL,
    permission INTEGER NOT NULL,
    level INTEGER NOT NULL,
    PRIMARY KEY (server_number, role_id, permission),
    FOREIGN KEY (server_number, role_id) REFERENCES roles (server_number, role_id) ON DELETE CASCADE
) STRICT, WITHOUT ROWID;

CREATE TABLE group_levels (
    server_number INTEGER NOT NULL,
    group_id INTEGER NOT NULL,
    permission INTEGER NOT NULL,
    level INTEGER NOT NULL,
    PRIMARY KEY (server_number, group_id, permission),
    FOREIGN KEY (server_number, group_id) REFERENCES groups (server_number, group_id) ON DELETE CASCADE
) STRICT, WITHOUT ROWID;

CREATE TABLE server_members (
    server_number INTEGER NOT NULL REFERENCES servers (server_number) ON DELETE CASCADE,
    account_id INTEGER NOT NULL REFERENCES accounts (account_id),
    role_id INTEGER NOT NULL,
    PRIMARY KEY (server_number, account_id),
    FOREIGN KEY (server_number, role_id) REFERENCES roles (server_number, role_id)
        DEFERRABLE INITIALLY DEFERRED
) STRICT, WITHOUT ROWID;

CREATE INDEX server_members_by_account ON server_members (account_id);
CREATE INDEX server_members_by_role ON server_members (server_number, role_id);

CREATE TABLE group_members (
    server_number INTEGER NOT NULL,
    account_id INTEGER NOT NULL,
    group_id INTEGER NOT NULL,
    PRIMARY KEY (server_number, account_id, group_id),
    FOREIGN KEY (server_number, account_id) REFERENCES server_members (server_number, account_id) ON DELETE CASCADE,
    FOREIGN KEY (server_number, group_id) REFERENCES groups (server_number, group_id) ON DELETE CASCADE
) STRICT, WITHOUT ROWID;

CREATE INDEX group_members_by_group ON group_members (server_number, group_id);
