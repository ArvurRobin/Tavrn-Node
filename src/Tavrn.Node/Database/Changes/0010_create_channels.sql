-- Headings above channels.
CREATE TABLE categories (
    server_number INTEGER NOT NULL REFERENCES servers (server_number) ON DELETE CASCADE,
    category_id INTEGER NOT NULL,
    name TEXT NOT NULL,
    position INTEGER NOT NULL,
    PRIMARY KEY (server_number, category_id)
) STRICT, WITHOUT ROWID;

CREATE TABLE channels (
    server_number INTEGER NOT NULL REFERENCES servers (server_number) ON DELETE CASCADE,
    channel_id INTEGER NOT NULL,
    -- See ChannelKind in channel.proto.
    kind INTEGER NOT NULL,
    name TEXT NOT NULL,
    topic TEXT NOT NULL,
    category_id INTEGER,
    position INTEGER NOT NULL,
    PRIMARY KEY (server_number, channel_id)
) STRICT, WITHOUT ROWID;

-- What a role, a group or a single member may do in one channel, where it differs from the whole Server. Unlike above,
-- a missing entry means "as on the whole Server", so the lowest level has an entry as well.
CREATE TABLE channel_levels (
    server_number INTEGER NOT NULL,
    channel_id INTEGER NOT NULL,
    -- See RuleTarget.cs.
    target_kind INTEGER NOT NULL,
    target_id INTEGER NOT NULL,
    permission INTEGER NOT NULL,
    level INTEGER NOT NULL,
    PRIMARY KEY (server_number, channel_id, target_kind, target_id, permission),
    FOREIGN KEY (server_number, channel_id) REFERENCES channels (server_number, channel_id) ON DELETE CASCADE
) STRICT, WITHOUT ROWID;

CREATE INDEX channel_levels_by_target ON channel_levels (server_number, target_kind, target_id);
