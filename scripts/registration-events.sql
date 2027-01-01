CREATE TABLE IF NOT EXISTS registration_outbox (
    event_id UUID PRIMARY KEY,
    event_type TEXT NOT NULL,
    registration_id INTEGER,
    student_id INTEGER NOT NULL,
    course_id INTEGER NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    published_at TIMESTAMPTZ
);

CREATE TABLE IF NOT EXISTS registration_audit (
    event_id UUID PRIMARY KEY,
    event_type TEXT NOT NULL,
    registration_id INTEGER,
    student_id INTEGER NOT NULL,
    course_id INTEGER NOT NULL,
    processed_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
