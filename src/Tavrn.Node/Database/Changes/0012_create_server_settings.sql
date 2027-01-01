-- What Node Admins allow all Servers, for each setting in ServerSetting in server.proto. Settings without an entry use
-- the values in SettingRules.cs.
CREATE TABLE server_setting_rules (
    setting INTEGER NOT NULL PRIMARY KEY,
    default_value INTEGER NOT NULL,
    lowest INTEGER NOT NULL,
    highest INTEGER NOT NULL
) STRICT;

-- Other limits for single Servers.
CREATE TABLE server_limits (
    server_number INTEGER NOT NULL REFERENCES servers (server_number) ON DELETE CASCADE,
    setting INTEGER NOT NULL,
    highest INTEGER NOT NULL,
    PRIMARY KEY (server_number, setting)
) STRICT, WITHOUT ROWID;

-- What the Servers have chosen. It stays when a limit becomes stricter, and counts again if the limit is lifted.
CREATE TABLE server_settings (
    server_number INTEGER NOT NULL REFERENCES servers (server_number) ON DELETE CASCADE,
    setting INTEGER NOT NULL,
    value INTEGER NOT NULL,
    PRIMARY KEY (server_number, setting)
) STRICT, WITHOUT ROWID;

-- Accounts that may create Servers, if Node Admins choose them one by one.
CREATE TABLE server_creators (
    account_id INTEGER NOT NULL PRIMARY KEY REFERENCES accounts (account_id)
) STRICT;

-- What people with special rights have done. Entries without a Server belong to the log of the Node.
-- Accounts appear with their number only, so that deleting an account also removes its name from here.
CREATE TABLE action_log (
    entry_id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    server_number INTEGER REFERENCES servers (server_number) ON DELETE CASCADE,
    happened_at INTEGER NOT NULL,
    -- See LoggedAction in action_log.proto.
    action INTEGER NOT NULL,
    actor_id INTEGER NOT NULL REFERENCES accounts (account_id),
    is_by_node_admin INTEGER NOT NULL CHECK (is_by_node_admin IN (0, 1)),
    account_id INTEGER REFERENCES accounts (account_id),
    subject TEXT NOT NULL,
    reason TEXT NOT NULL
) STRICT;

CREATE INDEX action_log_by_server ON action_log (server_number, entry_id);
