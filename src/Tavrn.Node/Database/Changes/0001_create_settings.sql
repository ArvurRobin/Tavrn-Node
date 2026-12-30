-- Settings that Node Admins change while the Node runs, such as its display name.
-- Settings needed before the database opens are in settings.json instead.
CREATE TABLE settings (
    key TEXT NOT NULL PRIMARY KEY,
    value TEXT NOT NULL
) STRICT, WITHOUT ROWID;
