CREATE TABLE read_model.jobs (
    name text PRIMARY KEY,
    status text NOT NULL CHECK (status IN ('pending', 'running', 'succeeded', 'failed')),
    attempts bigint NOT NULL DEFAULT 0,
    last_updated timestamptz NOT NULL DEFAULT now(),
    next_run timestamptz NOT NULL DEFAULT now(),
    lease_id uuid,
    lease_until timestamptz,
    CHECK ((status = 'running') = (lease_id IS NOT NULL)),
    CHECK ((lease_id IS NULL) = (lease_until IS NULL))
);

INSERT INTO read_model.jobs (name, status) VALUES ('reconcile-counters', 'pending');
