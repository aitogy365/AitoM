DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'core') THEN
        CREATE SCHEMA core;
    END IF;
END $EF$;
CREATE TABLE IF NOT EXISTS core.__ef_migrations_history (
    migration_id character varying(150) NOT NULL,
    product_version character varying(32) NOT NULL,
    CONSTRAINT pk___ef_migrations_history PRIMARY KEY (migration_id)
);

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'ingest') THEN
            CREATE SCHEMA ingest;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'core') THEN
            CREATE SCHEMA core;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE EXTENSION IF NOT EXISTS btree_gist;
    CREATE EXTENSION IF NOT EXISTS postgis;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE TABLE core.customer (
        customer_id uuid NOT NULL,
        code text NOT NULL,
        name text NOT NULL,
        status text NOT NULL,
        CONSTRAINT pk_customer PRIMARY KEY (customer_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE TABLE core.quantity_definition (
        quantity_id uuid NOT NULL,
        code text NOT NULL,
        dimension text NOT NULL,
        canonical_unit text NOT NULL,
        CONSTRAINT pk_quantity_definition PRIMARY KEY (quantity_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE TABLE core.project (
        project_id uuid NOT NULL,
        customer_id uuid NOT NULL,
        code text NOT NULL,
        name text NOT NULL,
        timezone text NOT NULL,
        status text NOT NULL,
        CONSTRAINT pk_project PRIMARY KEY (project_id),
        CONSTRAINT fk_project_customer_customer_id FOREIGN KEY (customer_id) REFERENCES core.customer (customer_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE TABLE core.measurement (
        measurement_id uuid NOT NULL,
        project_id uuid NOT NULL,
        point_id uuid,
        quantity_id uuid NOT NULL,
        code text NOT NULL,
        CONSTRAINT pk_measurement PRIMARY KEY (measurement_id),
        CONSTRAINT fk_measurement_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT,
        CONSTRAINT fk_measurement_quantity_definition_quantity_id FOREIGN KEY (quantity_id) REFERENCES core.quantity_definition (quantity_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE TABLE core.source_identity (
        source_identity_id uuid NOT NULL,
        project_id uuid NOT NULL,
        display_name text NOT NULL,
        secret_hash text NOT NULL,
        credential_version integer NOT NULL,
        status text NOT NULL,
        revoked_at timestamp with time zone,
        CONSTRAINT pk_source_identity PRIMARY KEY (source_identity_id),
        CONSTRAINT fk_source_identity_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE TABLE ingest.batch_journal (
        batch_id uuid NOT NULL,
        source_identity_id uuid NOT NULL,
        project_id uuid NOT NULL,
        schema_version text NOT NULL,
        payload_hash character(64) NOT NULL,
        payload jsonb NOT NULL,
        accepted_at timestamp with time zone NOT NULL,
        sample_count integer NOT NULL,
        status text NOT NULL,
        receipt_id uuid NOT NULL,
        receipt jsonb NOT NULL,
        CONSTRAINT pk_batch_journal PRIMARY KEY (batch_id),
        CONSTRAINT fk_batch_journal_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT,
        CONSTRAINT fk_batch_journal_source_identity_source_identity_id FOREIGN KEY (source_identity_id) REFERENCES core.source_identity (source_identity_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE TABLE core.signal_source (
        signal_source_id uuid NOT NULL,
        project_id uuid NOT NULL,
        source_identity_id uuid NOT NULL,
        kind text NOT NULL,
        CONSTRAINT pk_signal_source PRIMARY KEY (signal_source_id),
        CONSTRAINT ck_signal_source_kind CHECK (kind IN ('VIA_CHANNEL','DIRECT')),
        CONSTRAINT fk_signal_source_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT,
        CONSTRAINT fk_signal_source_source_identity_source_identity_id FOREIGN KEY (source_identity_id) REFERENCES core.source_identity (source_identity_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE TABLE ingest.outbox (
        job_id uuid NOT NULL,
        batch_id uuid NOT NULL,
        action text NOT NULL,
        status text NOT NULL,
        attempts integer NOT NULL,
        next_attempt_at timestamp with time zone,
        leased_until timestamp with time zone,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_outbox PRIMARY KEY (job_id),
        CONSTRAINT fk_outbox_batch_journal_batch_id FOREIGN KEY (batch_id) REFERENCES ingest.batch_journal (batch_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE TABLE ingest.sample_conflict (
        conflict_id uuid NOT NULL,
        source_identity_id uuid NOT NULL,
        source_sample_id text NOT NULL,
        signal_source_id uuid NOT NULL,
        measurement_id uuid NOT NULL,
        batch_id uuid NOT NULL,
        existing_payload_hash text NOT NULL,
        new_payload_hash text NOT NULL,
        detected_at timestamp with time zone NOT NULL,
        resolution text NOT NULL,
        CONSTRAINT pk_sample_conflict PRIMARY KEY (conflict_id),
        CONSTRAINT fk_sample_conflict_batch_journal_batch_id FOREIGN KEY (batch_id) REFERENCES ingest.batch_journal (batch_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE TABLE ingest.sample_ledger (
        sample_id uuid NOT NULL,
        source_identity_id uuid NOT NULL,
        source_sample_id text NOT NULL,
        signal_source_id uuid NOT NULL,
        measurement_id uuid NOT NULL,
        project_id uuid NOT NULL,
        batch_id uuid NOT NULL,
        measured_at timestamp with time zone NOT NULL,
        server_received_at timestamp with time zone NOT NULL,
        payload_hash character(64) NOT NULL,
        status text NOT NULL,
        reason_code text,
        mapping_revision integer,
        CONSTRAINT pk_sample_ledger PRIMARY KEY (sample_id),
        CONSTRAINT ck_sample_status CHECK (status IN ('ACCEPTED','QUARANTINED')),
        CONSTRAINT fk_sample_ledger_batch_journal_batch_id FOREIGN KEY (batch_id) REFERENCES ingest.batch_journal (batch_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE TABLE core.source_mapping_version (
        mapping_version_id uuid NOT NULL,
        signal_source_id uuid NOT NULL,
        measurement_id uuid NOT NULL,
        sensor_id uuid,
        channel_id uuid,
        effective_from timestamp with time zone NOT NULL,
        effective_to timestamp with time zone,
        recorded_at timestamp with time zone NOT NULL,
        revision integer NOT NULL,
        superseded_at timestamp with time zone,
        change_reason text NOT NULL,
        changed_by text NOT NULL,
        CONSTRAINT pk_source_mapping_version PRIMARY KEY (mapping_version_id),
        CONSTRAINT ck_source_mapping_interval CHECK (effective_to IS NULL OR effective_to > effective_from),
        CONSTRAINT fk_source_mapping_version_measurement_measurement_id FOREIGN KEY (measurement_id) REFERENCES core.measurement (measurement_id) ON DELETE RESTRICT,
        CONSTRAINT fk_source_mapping_version_signal_source_signal_source_id FOREIGN KEY (signal_source_id) REFERENCES core.signal_source (signal_source_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE INDEX ix_batch_journal_project_id ON ingest.batch_journal (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE INDEX ix_batch_journal_source_identity_id_accepted_at ON ingest.batch_journal (source_identity_id, accepted_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE UNIQUE INDEX ix_customer_code ON core.customer (code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE UNIQUE INDEX ix_measurement_project_id_code ON core.measurement (project_id, code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE INDEX ix_measurement_quantity_id ON core.measurement (quantity_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE INDEX ix_outbox_batch_id ON ingest.outbox (batch_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE INDEX ix_outbox_status_next_attempt_at ON ingest.outbox (status, next_attempt_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE UNIQUE INDEX ix_project_customer_id_code ON core.project (customer_id, code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE UNIQUE INDEX ix_quantity_definition_code ON core.quantity_definition (code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE INDEX ix_sample_conflict_batch_id ON ingest.sample_conflict (batch_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE INDEX ix_sample_ledger_batch_id ON ingest.sample_ledger (batch_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE INDEX ix_sample_ledger_project_id_measured_at ON ingest.sample_ledger (project_id, measured_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE UNIQUE INDEX ux_sample_identity ON ingest.sample_ledger (source_identity_id, source_sample_id, signal_source_id, measurement_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE INDEX ix_signal_source_project_id ON core.signal_source (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE INDEX ix_signal_source_source_identity_id ON core.signal_source (source_identity_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE INDEX ix_source_identity_project_id ON core.source_identity (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE UNIQUE INDEX ix_source_identity_secret_hash ON core.source_identity (secret_hash);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE INDEX ix_source_mapping_version_measurement_id ON core.source_mapping_version (measurement_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    CREATE INDEX ix_source_mapping_version_signal_source_id_effective_from ON core.source_mapping_version (signal_source_id, effective_from);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN

    ALTER TABLE core.source_mapping_version
      ADD CONSTRAINT ex_source_mapping_no_overlap
      EXCLUDE USING gist (
        signal_source_id WITH =,
        tstzrange(effective_from, effective_to, '[)') WITH &&
      ) WHERE (superseded_at IS NULL);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN

    CREATE OR REPLACE FUNCTION ingest.chan_sua_bang_chung() RETURNS trigger LANGUAGE plpgsql AS $$
    BEGIN
      RAISE EXCEPTION 'Bang chung tiep nhan la bat bien (%.%)', TG_TABLE_SCHEMA, TG_TABLE_NAME
        USING ERRCODE = 'integrity_constraint_violation';
    END $$;
    CREATE TRIGGER tg_batch_journal_bat_bien BEFORE UPDATE OF payload, payload_hash OR DELETE ON ingest.batch_journal
      FOR EACH ROW EXECUTE FUNCTION ingest.chan_sua_bang_chung();
    CREATE TRIGGER tg_sample_ledger_bat_bien BEFORE UPDATE OF payload_hash, measured_at, source_sample_id OR DELETE ON ingest.sample_ledger
      FOR EACH ROW EXECUTE FUNCTION ingest.chan_sua_bang_chung();
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123093240_G1_001_NenTangTiepNhan') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261123093240_G1_001_NenTangTiepNhan', '10.0.15');
    END IF;
END $EF$;
COMMIT;

