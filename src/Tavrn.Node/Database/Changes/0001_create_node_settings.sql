-- Settings of the Node itself, which Node Admins change while it runs, such as its display name.
-- Settings of a single Server do not belong here. They get their own table, in which every row names its Server.
-- Settings needed before the database opens are in settings.json instead.
CREATE TABLE node_settings (
    key TEXT NOT NULL PRIMARY KEY,
    value TEXT NOT NULL
) STRICT, WITHOUT ROWID;
