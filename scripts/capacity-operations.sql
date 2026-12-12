
-- Tuan 5: Luu lich su thao tac giu va tra cho
-- Chay sau migration InitialCreate

CREATE TABLE IF NOT EXISTS capacity_operations (
    operation_id VARCHAR(100) PRIMARY KEY,
    course_id INTEGER NOT NULL,
    action VARCHAR(20) NOT NULL,
    available_seats INTEGER NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),

    CONSTRAINT fk_capacity_course
        FOREIGN KEY (course_id)
        REFERENCES courses("Id"),

    CONSTRAINT chk_capacity_action
        CHECK (action IN ('Reserve', 'Release'))
);
