-- Reports that nobody has decided yet. They are deleted with the decision, and the log remembers that there was one.
CREATE TABLE reports (
    report_id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    -- Empty if someone without an account has used the public form.
    server_number INTEGER REFERENCES servers (server_number) ON DELETE CASCADE,
    channel_id INTEGER,
    message_id INTEGER,
    reporter_id INTEGER REFERENCES accounts (account_id),
    reason TEXT NOT NULL,
    reported_at INTEGER NOT NULL,
    -- From then on, Node Admins see it as well.
    visible_to_node_at INTEGER NOT NULL,

    -- Only from the public form: where the content is, and who has reported it.
    place TEXT,
    contact_name TEXT,
    contact_email TEXT,

    CHECK ((server_number IS NULL) = (reporter_id IS NULL))
) STRICT;

CREATE INDEX reports_by_server ON reports (server_number, report_id);
CREATE INDEX reports_by_reporter ON reports (reporter_id, server_number, message_id) WHERE reporter_id IS NOT NULL;
CREATE INDEX reports_for_node ON reports (visible_to_node_at);

-- What was decided about someone. It stays long enough for a complaint.
CREATE TABLE notices (
    notice_id INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    account_id INTEGER NOT NULL REFERENCES accounts (account_id),
    -- See NoticeKind in report.proto.
    kind INTEGER NOT NULL,
    created_at INTEGER NOT NULL,
    server_number INTEGER REFERENCES servers (server_number) ON DELETE SET NULL,
    place TEXT NOT NULL,
    text TEXT NOT NULL
) STRICT;

CREATE INDEX notices_by_account ON notices (account_id, notice_id);
CREATE INDEX notices_by_server ON notices (server_number) WHERE server_number IS NOT NULL;
CREATE INDEX notices_by_time ON notices (created_at);
