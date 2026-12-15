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
    VALUES ('20261123093240_G1_001_NenTangTiepNhan', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE TABLE core.collector (
        collector_id uuid NOT NULL,
        source_identity_id uuid NOT NULL,
        code text NOT NULL,
        software_version text,
        status text NOT NULL,
        CONSTRAINT pk_collector PRIMARY KEY (collector_id),
        CONSTRAINT fk_collector_source_identity_source_identity_id FOREIGN KEY (source_identity_id) REFERENCES core.source_identity (source_identity_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE TABLE core.datalogger (
        datalogger_id uuid NOT NULL,
        manufacturer text NOT NULL,
        model_code text NOT NULL,
        serial_number text NOT NULL,
        firmware_version text,
        status text NOT NULL,
        CONSTRAINT pk_datalogger PRIMARY KEY (datalogger_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE TABLE core.monitoring_point (
        point_id uuid NOT NULL,
        project_id uuid NOT NULL,
        code text NOT NULL,
        name text NOT NULL,
        point_type text NOT NULL,
        structure_element text,
        status text NOT NULL,
        CONSTRAINT pk_monitoring_point PRIMARY KEY (point_id),
        CONSTRAINT fk_monitoring_point_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE TABLE core.physical_sensor (
        sensor_id uuid NOT NULL,
        manufacturer text NOT NULL,
        model_code text NOT NULL,
        serial_number text NOT NULL,
        status text NOT NULL,
        CONSTRAINT pk_physical_sensor PRIMARY KEY (sensor_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE TABLE core.station (
        station_id uuid NOT NULL,
        project_id uuid NOT NULL,
        code text NOT NULL,
        name text NOT NULL,
        status text NOT NULL,
        CONSTRAINT pk_station PRIMARY KEY (station_id),
        CONSTRAINT fk_station_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE TABLE core.unit (
        code text COLLATE "C" NOT NULL,
        dimension text NOT NULL,
        name_vi text NOT NULL,
        name_en text NOT NULL,
        to_si_factor double precision NOT NULL,
        to_si_offset double precision NOT NULL,
        CONSTRAINT pk_unit PRIMARY KEY (code)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE TABLE core.physical_channel (
        channel_id uuid NOT NULL,
        datalogger_id uuid NOT NULL,
        channel_code text NOT NULL,
        signal_kind text,
        CONSTRAINT pk_physical_channel PRIMARY KEY (channel_id),
        CONSTRAINT fk_physical_channel_datalogger_datalogger_id FOREIGN KEY (datalogger_id) REFERENCES core.datalogger (datalogger_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE TABLE core.measurement_element (
        element_id uuid NOT NULL,
        sensor_id uuid NOT NULL,
        element_code text NOT NULL,
        CONSTRAINT pk_measurement_element PRIMARY KEY (element_id),
        CONSTRAINT fk_measurement_element_physical_sensor_sensor_id FOREIGN KEY (sensor_id) REFERENCES core.physical_sensor (sensor_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE TABLE core.station_device_assignment (
        assignment_id uuid NOT NULL,
        station_id uuid NOT NULL,
        device_kind text NOT NULL,
        device_id uuid NOT NULL,
        effective_from timestamp with time zone NOT NULL,
        effective_to timestamp with time zone,
        recorded_at timestamp with time zone NOT NULL,
        superseded_at timestamp with time zone,
        revision integer NOT NULL,
        change_reason text NOT NULL,
        changed_by text NOT NULL,
        CONSTRAINT pk_station_device_assignment PRIMARY KEY (assignment_id),
        CONSTRAINT ck_sda_interval CHECK (effective_to IS NULL OR effective_to > effective_from),
        CONSTRAINT ck_sda_kind CHECK (device_kind IN ('DATALOGGER','COLLECTOR')),
        CONSTRAINT fk_station_device_assignment_station_station_id FOREIGN KEY (station_id) REFERENCES core.station (station_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE TABLE core.installation_version (
        installation_version_id uuid NOT NULL,
        point_id uuid NOT NULL,
        sensor_id uuid NOT NULL,
        element_id uuid,
        effective_from timestamp with time zone NOT NULL,
        effective_to timestamp with time zone,
        recorded_at timestamp with time zone NOT NULL,
        superseded_at timestamp with time zone,
        revision integer NOT NULL,
        change_reason text NOT NULL,
        changed_by text NOT NULL,
        source_doc_id uuid,
        CONSTRAINT pk_installation_version PRIMARY KEY (installation_version_id),
        CONSTRAINT ck_installation_interval CHECK (effective_to IS NULL OR effective_to > effective_from),
        CONSTRAINT fk_installation_version_measurement_element_element_id FOREIGN KEY (element_id) REFERENCES core.measurement_element (element_id) ON DELETE RESTRICT,
        CONSTRAINT fk_installation_version_monitoring_point_point_id FOREIGN KEY (point_id) REFERENCES core.monitoring_point (point_id) ON DELETE RESTRICT,
        CONSTRAINT fk_installation_version_physical_sensor_sensor_id FOREIGN KEY (sensor_id) REFERENCES core.physical_sensor (sensor_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('%', 'dimensionless', 'percent', 'phần trăm', 0.01, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('°', 'angle', 'degree (angle)', 'độ (góc)', 0.017453292519943295, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('°C', 'temperature', 'degree Celsius', 'độ C', 1.0, 273.14999999999998);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('1', 'dimensionless', 'dimensionless', 'không thứ nguyên', 1.0, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('A', 'current', 'ampere', 'ampe', 1.0, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('bar', 'pressure', 'bar', 'bar', 100000.0, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('cm', 'length', 'centimetre', 'xentimét', 0.01, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('Hz', 'frequency', 'hertz', 'héc', 1.0, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('K', 'temperature', 'kelvin', 'kelvin', 1.0, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('kHz', 'frequency', 'kilohertz', 'kilôhéc', 1000.0, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('kN', 'force', 'kilonewton', 'kilôniutơn', 1000.0, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('kPa', 'pressure', 'kilopascal', 'kilôpascal', 1000.0, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('L/s', 'flow', 'litre per second', 'lít/giây', 0.001, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('m', 'length', 'metre', 'mét', 1.0, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('m3/s', 'flow', 'cubic metre per second', 'mét khối/giây', 1.0, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('mA', 'current', 'milliampere', 'miliampe', 0.001, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('mm', 'length', 'millimetre', 'milimét', 0.001, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('MPa', 'pressure', 'megapascal', 'mêgapascal', 1000000.0, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('mV', 'voltage', 'millivolt', 'milivôn', 0.001, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('N', 'force', 'newton', 'niutơn', 1.0, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('Pa', 'pressure', 'pascal', 'pascal', 1.0, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('rad', 'angle', 'radian', 'radian', 1.0, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('s', 'time', 'second', 'giây', 1.0, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('V', 'voltage', 'volt', 'vôn', 1.0, 0.0);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE INDEX ix_source_mapping_version_channel_id ON core.source_mapping_version (channel_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE INDEX ix_source_mapping_version_sensor_id ON core.source_mapping_version (sensor_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE INDEX ix_quantity_definition_canonical_unit ON core.quantity_definition (canonical_unit);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE INDEX ix_measurement_point_id ON core.measurement (point_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE UNIQUE INDEX ix_collector_code ON core.collector (code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE INDEX ix_collector_source_identity_id ON core.collector (source_identity_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE UNIQUE INDEX ix_datalogger_manufacturer_model_code_serial_number ON core.datalogger (manufacturer, model_code, serial_number);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE INDEX ix_installation_version_element_id ON core.installation_version (element_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE INDEX ix_installation_version_point_id_effective_from ON core.installation_version (point_id, effective_from);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE INDEX ix_installation_version_sensor_id ON core.installation_version (sensor_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE UNIQUE INDEX ix_measurement_element_sensor_id_element_code ON core.measurement_element (sensor_id, element_code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE UNIQUE INDEX ix_monitoring_point_project_id_code ON core.monitoring_point (project_id, code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE UNIQUE INDEX ix_physical_channel_datalogger_id_channel_code ON core.physical_channel (datalogger_id, channel_code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE UNIQUE INDEX ix_physical_sensor_manufacturer_model_code_serial_number ON core.physical_sensor (manufacturer, model_code, serial_number);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE UNIQUE INDEX ix_station_project_id_code ON core.station (project_id, code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE INDEX ix_station_device_assignment_device_id_effective_from ON core.station_device_assignment (device_id, effective_from);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    CREATE INDEX ix_station_device_assignment_station_id ON core.station_device_assignment (station_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    ALTER TABLE core.measurement ADD CONSTRAINT fk_measurement_monitoring_point_point_id FOREIGN KEY (point_id) REFERENCES core.monitoring_point (point_id) ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    ALTER TABLE core.quantity_definition ADD CONSTRAINT fk_quantity_definition_unit_canonical_unit FOREIGN KEY (canonical_unit) REFERENCES core.unit (code) ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    ALTER TABLE core.source_mapping_version ADD CONSTRAINT fk_source_mapping_version_physical_channel_channel_id FOREIGN KEY (channel_id) REFERENCES core.physical_channel (channel_id) ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    ALTER TABLE core.source_mapping_version ADD CONSTRAINT fk_source_mapping_version_physical_sensor_sensor_id FOREIGN KEY (sensor_id) REFERENCES core.physical_sensor (sensor_id) ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN

    ALTER TABLE core.station_device_assignment
      ADD CONSTRAINT ex_station_device_no_overlap EXCLUDE USING gist (
        device_kind WITH =, device_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&
      ) WHERE (superseded_at IS NULL);
    ALTER TABLE core.installation_version
      ADD CONSTRAINT ex_installation_sensor_no_overlap EXCLUDE USING gist (
        sensor_id WITH =,
        (COALESCE(element_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =,
        tstzrange(effective_from, effective_to, '[)') WITH &&
      ) WHERE (superseded_at IS NULL);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN

    CREATE OR REPLACE FUNCTION core.kiem_anh_xa_nguon() RETURNS trigger LANGUAGE plpgsql AS $$
    DECLARE v_kind text; v_src_project uuid; v_meas_project uuid;
    BEGIN
      SELECT kind, project_id INTO v_kind, v_src_project FROM core.signal_source WHERE signal_source_id = NEW.signal_source_id;
      SELECT project_id INTO v_meas_project FROM core.measurement WHERE measurement_id = NEW.measurement_id;
      IF v_kind = 'VIA_CHANNEL' AND NEW.channel_id IS NULL THEN
        RAISE EXCEPTION 'Nguon VIA_CHANNEL bat buoc co channel_id' USING ERRCODE = 'check_violation';
      END IF;
      IF v_kind = 'DIRECT' AND NEW.channel_id IS NOT NULL THEN
        RAISE EXCEPTION 'Nguon DIRECT khong duoc gan kenh vat ly' USING ERRCODE = 'check_violation';
      END IF;
      IF v_src_project IS DISTINCT FROM v_meas_project THEN
        RAISE EXCEPTION 'Anh xa cheo du an bi cam' USING ERRCODE = 'check_violation';
      END IF;
      RETURN NEW;
    END $$;
    CREATE TRIGGER tg_source_mapping_kiem BEFORE INSERT OR UPDATE ON core.source_mapping_version
      FOR EACH ROW EXECUTE FUNCTION core.kiem_anh_xa_nguon();

    CREATE OR REPLACE FUNCTION core.kiem_measurement_cung_du_an() RETURNS trigger LANGUAGE plpgsql AS $$
    BEGIN
      IF NEW.point_id IS NOT NULL AND NOT EXISTS (
           SELECT 1 FROM core.monitoring_point p WHERE p.point_id = NEW.point_id AND p.project_id = NEW.project_id) THEN
        RAISE EXCEPTION 'Diem quan trac va dai luong phai cung du an' USING ERRCODE = 'check_violation';
      END IF;
      RETURN NEW;
    END $$;
    CREATE TRIGGER tg_measurement_cung_du_an BEFORE INSERT OR UPDATE ON core.measurement
      FOR EACH ROW EXECUTE FUNCTION core.kiem_measurement_cung_du_an();
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123094530_G1_002_ThucTheThietBi') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261123094530_G1_002_ThucTheThietBi', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123102008_G1_003_TaiKhoanPhanQuyen') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'auth') THEN
            CREATE SCHEMA auth;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123102008_G1_003_TaiKhoanPhanQuyen') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'ops') THEN
            CREATE SCHEMA ops;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123102008_G1_003_TaiKhoanPhanQuyen') THEN
    CREATE TABLE auth.account (
        account_id uuid NOT NULL,
        email text NOT NULL,
        display_name text NOT NULL,
        password_hash text NOT NULL,
        role text NOT NULL,
        customer_id uuid,
        preferred_language text NOT NULL,
        status text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        security_stamp integer NOT NULL,
        CONSTRAINT pk_account PRIMARY KEY (account_id),
        CONSTRAINT ck_account_customer_role CHECK ((role = 'CUSTOMER_VIEWER') = (customer_id IS NOT NULL)),
        CONSTRAINT ck_account_email_lower CHECK (email = lower(email)),
        CONSTRAINT ck_account_role CHECK (role IN ('AITOGY_ADMIN','CUSTOMER_VIEWER')),
        CONSTRAINT fk_account_customer_customer_id FOREIGN KEY (customer_id) REFERENCES core.customer (customer_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123102008_G1_003_TaiKhoanPhanQuyen') THEN
    CREATE TABLE ops.audit_event (
        audit_id uuid NOT NULL,
        at timestamp with time zone NOT NULL,
        actor text NOT NULL,
        action text NOT NULL,
        target_kind text NOT NULL,
        target_id uuid,
        project_id uuid,
        detail jsonb,
        correlation_id text NOT NULL,
        CONSTRAINT pk_audit_event PRIMARY KEY (audit_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123102008_G1_003_TaiKhoanPhanQuyen') THEN
    CREATE TABLE auth.project_grant (
        grant_id uuid NOT NULL,
        account_id uuid NOT NULL,
        project_id uuid NOT NULL,
        effective_from timestamp with time zone NOT NULL,
        effective_to timestamp with time zone,
        recorded_at timestamp with time zone NOT NULL,
        superseded_at timestamp with time zone,
        granted_by text NOT NULL,
        change_reason text NOT NULL,
        CONSTRAINT pk_project_grant PRIMARY KEY (grant_id),
        CONSTRAINT ck_grant_interval CHECK (effective_to IS NULL OR effective_to > effective_from),
        CONSTRAINT fk_project_grant_account_account_id FOREIGN KEY (account_id) REFERENCES auth.account (account_id) ON DELETE RESTRICT,
        CONSTRAINT fk_project_grant_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123102008_G1_003_TaiKhoanPhanQuyen') THEN
    CREATE INDEX ix_account_customer_id ON auth.account (customer_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123102008_G1_003_TaiKhoanPhanQuyen') THEN
    CREATE UNIQUE INDEX ix_account_email ON auth.account (email);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123102008_G1_003_TaiKhoanPhanQuyen') THEN
    CREATE INDEX ix_audit_event_project_id_at ON ops.audit_event (project_id, at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123102008_G1_003_TaiKhoanPhanQuyen') THEN
    CREATE INDEX ix_project_grant_account_id_project_id ON auth.project_grant (account_id, project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123102008_G1_003_TaiKhoanPhanQuyen') THEN
    CREATE INDEX ix_project_grant_project_id ON auth.project_grant (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123102008_G1_003_TaiKhoanPhanQuyen') THEN

    ALTER TABLE auth.project_grant
      ADD CONSTRAINT ex_project_grant_no_overlap EXCLUDE USING gist (
        account_id WITH =, project_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&
      ) WHERE (superseded_at IS NULL);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123102008_G1_003_TaiKhoanPhanQuyen') THEN

    CREATE OR REPLACE FUNCTION auth.kiem_cap_quyen() RETURNS trigger LANGUAGE plpgsql AS $$
    DECLARE v_role text; v_acc_customer uuid; v_proj_customer uuid;
    BEGIN
      SELECT role, customer_id INTO v_role, v_acc_customer FROM auth.account WHERE account_id = NEW.account_id;
      SELECT customer_id INTO v_proj_customer FROM core.project WHERE project_id = NEW.project_id;
      IF v_role IS DISTINCT FROM 'CUSTOMER_VIEWER' THEN
        RAISE EXCEPTION 'Chi cap quyen du an cho tai khoan khach hang' USING ERRCODE = 'check_violation';
      END IF;
      IF v_acc_customer IS DISTINCT FROM v_proj_customer THEN
        RAISE EXCEPTION 'Du an khong thuoc khach hang cua tai khoan' USING ERRCODE = 'check_violation';
      END IF;
      RETURN NEW;
    END $$;
    CREATE TRIGGER tg_project_grant_kiem BEFORE INSERT OR UPDATE OF account_id, project_id ON auth.project_grant
      FOR EACH ROW EXECUTE FUNCTION auth.kiem_cap_quyen();
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123102008_G1_003_TaiKhoanPhanQuyen') THEN

    CREATE OR REPLACE FUNCTION ops.chan_sua_kiem_toan() RETURNS trigger LANGUAGE plpgsql AS $$
    BEGIN
      RAISE EXCEPTION 'Nhat ky kiem toan chi ghi them' USING ERRCODE = 'integrity_constraint_violation';
    END $$;
    CREATE TRIGGER tg_audit_chi_ghi_them BEFORE UPDATE OR DELETE ON ops.audit_event
      FOR EACH ROW EXECUTE FUNCTION ops.chan_sua_kiem_toan();
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123102008_G1_003_TaiKhoanPhanQuyen') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261123102008_G1_003_TaiKhoanPhanQuyen', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123103325_G1_004_DoiSoatClickHouse') THEN
    CREATE TABLE ingest.reconciliation_run (
        run_id uuid NOT NULL,
        started_at timestamp with time zone NOT NULL,
        finished_at timestamp with time zone NOT NULL,
        batches_checked integer NOT NULL,
        batches_repaired integer NOT NULL,
        samples_inserted bigint NOT NULL,
        CONSTRAINT pk_reconciliation_run PRIMARY KEY (run_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123103325_G1_004_DoiSoatClickHouse') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261123103325_G1_004_DoiSoatClickHouse', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123104625_G1_005_KhoaDangNhap') THEN
    ALTER TABLE auth.account ADD failed_login_count integer NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123104625_G1_005_KhoaDangNhap') THEN
    ALTER TABLE auth.account ADD lockout_until timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123104625_G1_005_KhoaDangNhap') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261123104625_G1_005_KhoaDangNhap', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN
    ALTER TABLE core.datalogger ADD clock_timezone text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN
    ALTER TABLE core.datalogger ADD connection_config jsonb;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN
    ALTER TABLE core.datalogger ADD profile_code text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN
    ALTER TABLE core.datalogger ADD transport text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN
    CREATE TABLE ops.collector_health (
        source_identity_id uuid NOT NULL,
        project_id uuid NOT NULL,
        reported_at timestamp with time zone NOT NULL,
        received_at timestamp with time zone NOT NULL,
        collector_version text,
        snapshot jsonb NOT NULL,
        CONSTRAINT pk_collector_health PRIMARY KEY (source_identity_id),
        CONSTRAINT fk_collector_health_source_identity_source_identity_id FOREIGN KEY (source_identity_id) REFERENCES core.source_identity (source_identity_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN
    CREATE TABLE core.device_profile (
        code text NOT NULL,
        manufacturer text NOT NULL,
        model_code text NOT NULL,
        interface_type text NOT NULL,
        spec_version text NOT NULL,
        clock_policy text NOT NULL,
        min_cycle_seconds integer,
        approval_status text NOT NULL,
        source_doc text NOT NULL,
        notes text,
        CONSTRAINT ak_device_profiles_code PRIMARY KEY (code),
        CONSTRAINT ck_device_profile_approval CHECK (approval_status IN ('APPROVED','BLOCKED_VENDOR_SPEC','DRAFT')),
        CONSTRAINT ck_device_profile_clock CHECK (clock_policy IN ('SOURCE_CLOCK','EDGE_ASSIGNED'))
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN
    CREATE TABLE ops.edge_diagnostic (
        diagnostic_id uuid NOT NULL,
        source_identity_id uuid NOT NULL,
        project_id uuid NOT NULL,
        occurred_at timestamp with time zone NOT NULL,
        received_at timestamp with time zone NOT NULL,
        code text NOT NULL,
        device_serial text,
        detail jsonb,
        CONSTRAINT pk_edge_diagnostic PRIMARY KEY (diagnostic_id),
        CONSTRAINT fk_edge_diagnostic_source_identity_source_identity_id FOREIGN KEY (source_identity_id) REFERENCES core.source_identity (source_identity_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN
    CREATE TABLE ingest.raw_artifact (
        artifact_id uuid NOT NULL,
        source_identity_id uuid NOT NULL,
        project_id uuid NOT NULL,
        sha256 text NOT NULL,
        size_bytes integer NOT NULL,
        content_type text NOT NULL,
        content bytea NOT NULL,
        adapter text NOT NULL,
        parser_version text NOT NULL,
        device_serial text,
        captured_at timestamp with time zone NOT NULL,
        received_at timestamp with time zone NOT NULL,
        parse_status text NOT NULL,
        parse_note text,
        CONSTRAINT pk_raw_artifact PRIMARY KEY (artifact_id),
        CONSTRAINT ck_raw_artifact_sha CHECK (sha256 ~ '^[0-9a-f]{64}$'),
        CONSTRAINT ck_raw_artifact_status CHECK (parse_status IN ('PARSED','QUARANTINED','REJECTED','PENDING_PROFILE')),
        CONSTRAINT fk_raw_artifact_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT,
        CONSTRAINT fk_raw_artifact_source_identity_source_identity_id FOREIGN KEY (source_identity_id) REFERENCES core.source_identity (source_identity_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN
    CREATE TABLE ingest.unregistered_device (
        id uuid NOT NULL,
        source_identity_id uuid NOT NULL,
        project_id uuid NOT NULL,
        manufacturer text NOT NULL,
        serial_number text NOT NULL,
        first_seen_at timestamp with time zone NOT NULL,
        last_seen_at timestamp with time zone NOT NULL,
        seen_count bigint NOT NULL,
        last_artifact_id uuid,
        CONSTRAINT pk_unregistered_device PRIMARY KEY (id),
        CONSTRAINT fk_unregistered_device_source_identity_source_identity_id FOREIGN KEY (source_identity_id) REFERENCES core.source_identity (source_identity_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN
    INSERT INTO core.device_profile (code, approval_status, clock_policy, interface_type, manufacturer, min_cycle_seconds, model_code, notes, source_doc, spec_version)
    VALUES ('GEOSITER_OGMIX2026_R03', 'BLOCKED_VENDOR_SPEC', 'SOURCE_CLOCK', 'TCP_PUSH', 'Geositer', NULL, 'OG-MIX2026', 'Thiếu phụ lục opcode/checksum/mẫu hex (GEO-R03-ICD-11).', 'AitoMonitoring_GEOSITER_R03_SRS_ICD; OG-MIX2026 Q&A', 'R03');
    INSERT INTO core.device_profile (code, approval_status, clock_policy, interface_type, manufacturer, min_cycle_seconds, model_code, notes, source_doc, spec_version)
    VALUES ('GEOSITER_VWRTU_R03', 'APPROVED', 'SOURCE_CLOCK', 'TCP_PUSH', 'Geositer', NULL, 'VW-RTU', 'SL651 ASCII 30/32/33/37H; TT yyMMddHHmm theo đồng hồ thiết bị – múi giờ phải xác minh tại thiết bị (GEO-R03-SRS-10).', 'AitoMonitoring_GEOSITER_R03_SRS_ICD; Vibrating Wire RTU Parsing (EN)', 'R03');
    INSERT INTO core.device_profile (code, approval_status, clock_policy, interface_type, manufacturer, min_cycle_seconds, model_code, notes, source_doc, spec_version)
    VALUES ('HUASI_C2000_R02', 'BLOCKED_VENDOR_SPEC', 'SOURCE_CLOCK', 'SFTP_FILE', 'Huasi', NULL, 'C2000', 'Chưa có CSV thật của hãng (C2K-M01) và hệ trục X/Y/Z (C2K-M02): chỉ nhận và lưu tệp, không phân tích.', 'AitoMonitoring_HUASI_C2000_SRS-ICD_ThuatToan_R02', 'R02');
    INSERT INTO core.device_profile (code, approval_status, clock_policy, interface_type, manufacturer, min_cycle_seconds, model_code, notes, source_doc, spec_version)
    VALUES ('HUASI_DCT20S_R02', 'APPROVED', 'SOURCE_CLOCK', 'TCP_PUSH', 'Huasi', 300, 'DCT20S', 'Chu kỳ dây rung >= 300 s theo thư hãng (DCT-M01). Lệnh lịch sử D0/D2/D3 khóa đến khi có bản tin hãng (DCT-M02).', 'AitoMonitoring_HUASI_DCT20S_SRS-ICD_ThuatToan_R02; Huasi DCT20S V2.3.2', 'R02');
    INSERT INTO core.device_profile (code, approval_status, clock_policy, interface_type, manufacturer, min_cycle_seconds, model_code, notes, source_doc, spec_version)
    VALUES ('SENECA_Z8AI_R02', 'APPROVED', 'EDGE_ASSIGNED', 'MODBUS_RTU', 'Seneca', NULL, 'Z-8AI', 'Không có đồng hồ mẫu: thời gian = lúc collector đọc (EDGE_ASSIGNED). Chỉ đọc; ghi cấu hình là bảo trì có phê duyệt.', 'AitoMonitoring_SENECA_Z8AI_SRS-ICD_ThuatToan_R02_TCP_4G; BIEN_BAN_CHOT_SENECA_R02; Seneca MI00259-3-EN', 'R02');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN
    CREATE INDEX ix_datalogger_profile_code ON core.datalogger (profile_code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN
    ALTER TABLE core.datalogger ADD CONSTRAINT ck_datalogger_transport CHECK (transport IS NULL OR transport IN ('RS485','MODBUS_TCP','TCP_PUSH','SFTP_FILE','HTTP_PUSH','MQTT'));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN
    CREATE INDEX ix_edge_diagnostic_source_identity_id_occurred_at ON ops.edge_diagnostic (source_identity_id, occurred_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN
    CREATE INDEX ix_raw_artifact_project_id_received_at ON ingest.raw_artifact (project_id, received_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN
    CREATE UNIQUE INDEX ix_raw_artifact_source_identity_id_sha256 ON ingest.raw_artifact (source_identity_id, sha256);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN
    CREATE UNIQUE INDEX ix_unregistered_device_source_identity_id_manufacturer_serial_ ON ingest.unregistered_device (source_identity_id, manufacturer, serial_number);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN
    ALTER TABLE core.datalogger ADD CONSTRAINT fk_datalogger_device_profiles_profile_code FOREIGN KEY (profile_code) REFERENCES core.device_profile (code) ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN

    CREATE TRIGGER tg_raw_artifact_bat_bien BEFORE UPDATE OF content, sha256, size_bytes, captured_at OR DELETE ON ingest.raw_artifact
      FOR EACH ROW EXECUTE FUNCTION ingest.chan_sua_bang_chung();
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN

    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT SELECT ON core.device_profile TO aito_app;
        GRANT SELECT, INSERT, UPDATE ON ingest.raw_artifact, ingest.unregistered_device, ops.collector_health TO aito_app;
        GRANT SELECT, INSERT ON ops.edge_diagnostic TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123123122_G2_001_NenTangThietBi') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261123123122_G2_001_NenTangThietBi', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'eng') THEN
            CREATE SCHEMA eng;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    ALTER TABLE core.physical_sensor ADD sensor_profile_code text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    CREATE TABLE eng.baseline_version (
        baseline_id uuid NOT NULL,
        measurement_id uuid NOT NULL,
        value double precision NOT NULL,
        unit text NOT NULL,
        period_from timestamp with time zone NOT NULL,
        period_to timestamp with time zone NOT NULL,
        method text NOT NULL,
        effective_from timestamp with time zone NOT NULL,
        effective_to timestamp with time zone,
        recorded_at timestamp with time zone NOT NULL,
        superseded_at timestamp with time zone,
        status text NOT NULL,
        created_by text NOT NULL,
        approved_by text,
        approved_at timestamp with time zone,
        note text,
        CONSTRAINT pk_baseline_version PRIMARY KEY (baseline_id),
        CONSTRAINT ck_baseline_interval CHECK (effective_to IS NULL OR effective_to > effective_from),
        CONSTRAINT ck_baseline_period CHECK (period_to > period_from),
        CONSTRAINT ck_baseline_status CHECK (status IN ('DRAFT','APPROVED','REJECTED')),
        CONSTRAINT fk_baseline_version_measurements_measurement_id FOREIGN KEY (measurement_id) REFERENCES core.measurement (measurement_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    CREATE TABLE eng.calibration_version (
        calibration_id uuid NOT NULL,
        sensor_id uuid NOT NULL,
        certificate_no text NOT NULL,
        coefficients jsonb NOT NULL,
        output_unit text NOT NULL,
        effective_from timestamp with time zone NOT NULL,
        effective_to timestamp with time zone,
        recorded_at timestamp with time zone NOT NULL,
        superseded_at timestamp with time zone,
        status text NOT NULL,
        created_by text NOT NULL,
        approved_by text,
        approved_at timestamp with time zone,
        note text,
        certificate_file bytea,
        certificate_file_name text,
        certificate_sha256 text,
        CONSTRAINT pk_calibration_version PRIMARY KEY (calibration_id),
        CONSTRAINT ck_calibration_interval CHECK (effective_to IS NULL OR effective_to > effective_from),
        CONSTRAINT ck_calibration_status CHECK (status IN ('DRAFT','APPROVED','REJECTED')),
        CONSTRAINT fk_calibration_version_physical_sensor_sensor_id FOREIGN KEY (sensor_id) REFERENCES core.physical_sensor (sensor_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    CREATE TABLE eng.formula_version (
        formula_id uuid NOT NULL,
        project_id uuid NOT NULL,
        output_measurement_id uuid NOT NULL,
        sensor_id uuid NOT NULL,
        method text NOT NULL,
        frequency_measurement_id uuid NOT NULL,
        temperature_measurement_id uuid,
        parameters jsonb NOT NULL,
        effective_from timestamp with time zone NOT NULL,
        effective_to timestamp with time zone,
        recorded_at timestamp with time zone NOT NULL,
        superseded_at timestamp with time zone,
        revision integer NOT NULL,
        status text NOT NULL,
        created_by text NOT NULL,
        approved_by text,
        approved_at timestamp with time zone,
        note text,
        CONSTRAINT pk_formula_version PRIMARY KEY (formula_id),
        CONSTRAINT ck_formula_interval CHECK (effective_to IS NULL OR effective_to > effective_from),
        CONSTRAINT ck_formula_status CHECK (status IN ('DRAFT','APPROVED','REJECTED')),
        CONSTRAINT fk_formula_version_measurements_frequency_measurement_id FOREIGN KEY (frequency_measurement_id) REFERENCES core.measurement (measurement_id) ON DELETE RESTRICT,
        CONSTRAINT fk_formula_version_measurements_output_measurement_id FOREIGN KEY (output_measurement_id) REFERENCES core.measurement (measurement_id) ON DELETE RESTRICT,
        CONSTRAINT fk_formula_version_measurements_temperature_measurement_id FOREIGN KEY (temperature_measurement_id) REFERENCES core.measurement (measurement_id) ON DELETE RESTRICT,
        CONSTRAINT fk_formula_version_physical_sensor_sensor_id FOREIGN KEY (sensor_id) REFERENCES core.physical_sensor (sensor_id) ON DELETE RESTRICT,
        CONSTRAINT fk_formula_version_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    CREATE TABLE eng.sensor_profile (
        code text NOT NULL,
        manufacturer text NOT NULL,
        model_code text NOT NULL,
        sensor_group text NOT NULL,
        allowed_methods text[] NOT NULL,
        source_doc text NOT NULL,
        verification_level integer NOT NULL,
        status text NOT NULL,
        notes text,
        CONSTRAINT pk_sensor_profile PRIMARY KEY (code),
        CONSTRAINT ck_sensor_profile_level CHECK (verification_level BETWEEN 1 AND 4),
        CONSTRAINT ck_sensor_profile_status CHECK (status IN ('DRAFT','VERIFIED','REJECTED'))
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    CREATE TABLE eng.zero_reading (
        zero_id uuid NOT NULL,
        sensor_id uuid NOT NULL,
        r0digit double precision NOT NULL,
        t0celsius double precision,
        read_at timestamp with time zone NOT NULL,
        method text NOT NULL,
        effective_from timestamp with time zone NOT NULL,
        effective_to timestamp with time zone,
        recorded_at timestamp with time zone NOT NULL,
        superseded_at timestamp with time zone,
        status text NOT NULL,
        created_by text NOT NULL,
        approved_by text,
        approved_at timestamp with time zone,
        note text,
        CONSTRAINT pk_zero_reading PRIMARY KEY (zero_id),
        CONSTRAINT ck_zero_interval CHECK (effective_to IS NULL OR effective_to > effective_from),
        CONSTRAINT ck_zero_status CHECK (status IN ('DRAFT','APPROVED','REJECTED')),
        CONSTRAINT fk_zero_reading_physical_sensor_sensor_id FOREIGN KEY (sensor_id) REFERENCES core.physical_sensor (sensor_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    CREATE TABLE eng.calculation_run (
        run_id uuid NOT NULL,
        formula_id uuid NOT NULL,
        project_id uuid NOT NULL,
        kind text NOT NULL,
        from_time timestamp with time zone,
        to_time timestamp with time zone,
        started_at timestamp with time zone NOT NULL,
        finished_at timestamp with time zone,
        status text NOT NULL,
        input_count integer NOT NULL,
        result_count integer NOT NULL,
        unavailable_count integer NOT NULL,
        engine_version text NOT NULL,
        requested_by text,
        reason text,
        error text,
        CONSTRAINT pk_calculation_run PRIMARY KEY (run_id),
        CONSTRAINT ck_run_kind CHECK (kind IN ('AUTO','RECALC')),
        CONSTRAINT ck_run_status CHECK (status IN ('RUNNING','DONE','FAILED')),
        CONSTRAINT fk_calculation_run_formula_version_formula_id FOREIGN KEY (formula_id) REFERENCES eng.formula_version (formula_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    CREATE TABLE eng.formula_watermark (
        formula_id uuid NOT NULL,
        last_persisted_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_formula_watermark PRIMARY KEY (formula_id),
        CONSTRAINT fk_formula_watermark_formula_version_formula_id FOREIGN KEY (formula_id) REFERENCES eng.formula_version (formula_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    INSERT INTO eng.sensor_profile (code, allowed_methods, manufacturer, model_code, notes, sensor_group, source_doc, status, verification_level)
    VALUES ('BGK_4500SV', ARRAY['VW_BGK_LINEAR','VW_BGK_POLY2']::text[], 'BGK', '4500SV/SVR', 'Áp kế/đo mực nước dây rung có thông hơi. Hệ số G/K hoặc A/B/K theo Inspection Certificate của từng serial; C tính lại từ zero hiện trường.', 'VW-PZ', 'BGK-4500SV/SVR Vibrating Wire Water Level Meter – Installation and Operation Manual Rev. A 2025 (thư mục DAQ/Geositer)', 'VERIFIED', 2);
    INSERT INTO eng.sensor_profile (code, allowed_methods, manufacturer, model_code, notes, sensor_group, source_doc, status, verification_level)
    VALUES ('GEOSITER_VW_CRACK', ARRAY['VW_GEOSITER_CRACK_LINEAR']::text[], 'Geositer', 'VW Crack Meter', 'D = (R1−R0)·G + (T1−T0)·K. Ví dụ số trong tài liệu hãng sai số học (12.446 thay vì 3.916 mm) – G3-R07, đã hỏi hãng.', 'VW-JM', 'Geositer Vibrating Wire Crack Meter manual §5.1', 'VERIFIED', 2);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    CREATE INDEX ix_physical_sensor_sensor_profile_code ON core.physical_sensor (sensor_profile_code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    CREATE INDEX ix_baseline_version_measurement_id_effective_from ON eng.baseline_version (measurement_id, effective_from);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    CREATE INDEX ix_calculation_run_formula_id ON eng.calculation_run (formula_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    CREATE INDEX ix_calculation_run_project_id_started_at ON eng.calculation_run (project_id, started_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    CREATE INDEX ix_calibration_version_sensor_id_effective_from ON eng.calibration_version (sensor_id, effective_from);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    CREATE INDEX ix_formula_version_frequency_measurement_id ON eng.formula_version (frequency_measurement_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    CREATE INDEX ix_formula_version_output_measurement_id_effective_from ON eng.formula_version (output_measurement_id, effective_from);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    CREATE INDEX ix_formula_version_project_id ON eng.formula_version (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    CREATE INDEX ix_formula_version_sensor_id ON eng.formula_version (sensor_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    CREATE INDEX ix_formula_version_temperature_measurement_id ON eng.formula_version (temperature_measurement_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    CREATE INDEX ix_zero_reading_sensor_id_effective_from ON eng.zero_reading (sensor_id, effective_from);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    ALTER TABLE core.physical_sensor ADD CONSTRAINT fk_physical_sensor_sensor_profile_sensor_profile_code FOREIGN KEY (sensor_profile_code) REFERENCES eng.sensor_profile (code) ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN

    ALTER TABLE eng.calibration_version ADD CONSTRAINT ex_calibration_approved_no_overlap EXCLUDE USING gist (
      sensor_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&) WHERE (status = 'APPROVED' AND superseded_at IS NULL);
    ALTER TABLE eng.zero_reading ADD CONSTRAINT ex_zero_approved_no_overlap EXCLUDE USING gist (
      sensor_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&) WHERE (status = 'APPROVED' AND superseded_at IS NULL);
    ALTER TABLE eng.baseline_version ADD CONSTRAINT ex_baseline_approved_no_overlap EXCLUDE USING gist (
      measurement_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&) WHERE (status = 'APPROVED' AND superseded_at IS NULL);
    ALTER TABLE eng.formula_version ADD CONSTRAINT ex_formula_approved_no_overlap EXCLUDE USING gist (
      output_measurement_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&) WHERE (status = 'APPROVED' AND superseded_at IS NULL);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN

    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT USAGE ON SCHEMA eng TO aito_app;
        GRANT SELECT ON eng.sensor_profile TO aito_app;
        GRANT SELECT, INSERT, UPDATE ON eng.calibration_version, eng.zero_reading, eng.baseline_version, eng.formula_version,
          eng.calculation_run, eng.formula_watermark TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123133306_G3_001_LoiTinhToanKyThuat') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261123133306_G3_001_LoiTinhToanKyThuat', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123140146_G4_001_XacThucHaiLop') THEN
    ALTER TABLE auth.account ADD mfa_enabled_at timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123140146_G4_001_XacThucHaiLop') THEN
    ALTER TABLE auth.account ADD mfa_last_step bigint NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123140146_G4_001_XacThucHaiLop') THEN
    ALTER TABLE auth.account ADD mfa_pending_secret_protected bytea;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123140146_G4_001_XacThucHaiLop') THEN
    ALTER TABLE auth.account ADD mfa_recovery_hashes text[] NOT NULL DEFAULT ARRAY[]::text[];
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123140146_G4_001_XacThucHaiLop') THEN
    ALTER TABLE auth.account ADD mfa_secret_protected bytea;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123140146_G4_001_XacThucHaiLop') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261123140146_G4_001_XacThucHaiLop', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123143917_GIS_001_NenDuLieuKhongGian') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'geo') THEN
            CREATE SCHEMA geo;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123143917_GIS_001_NenDuLieuKhongGian') THEN
    CREATE TABLE geo.depth_position (
        depth_id uuid NOT NULL,
        project_id uuid NOT NULL,
        point_id uuid NOT NULL,
        sensor_id uuid NOT NULL,
        element_id uuid,
        measured_depth_m double precision NOT NULL,
        tip_elevation_m double precision,
        vertical_datum text,
        inclined boolean NOT NULL,
        source_doc text NOT NULL,
        effective_from timestamp with time zone NOT NULL,
        effective_to timestamp with time zone,
        recorded_at timestamp with time zone NOT NULL,
        superseded_at timestamp with time zone,
        status text NOT NULL,
        created_by text NOT NULL,
        approved_by text,
        approved_at timestamp with time zone,
        note text,
        CONSTRAINT pk_depth_position PRIMARY KEY (depth_id),
        CONSTRAINT ck_depth_interval CHECK (effective_to IS NULL OR effective_to > effective_from),
        CONSTRAINT ck_depth_md CHECK (measured_depth_m >= 0),
        CONSTRAINT ck_depth_status CHECK (status IN ('DRAFT','APPROVED','REJECTED')),
        CONSTRAINT fk_depth_position_monitoring_point_point_id FOREIGN KEY (point_id) REFERENCES core.monitoring_point (point_id) ON DELETE RESTRICT,
        CONSTRAINT fk_depth_position_physical_sensor_sensor_id FOREIGN KEY (sensor_id) REFERENCES core.physical_sensor (sensor_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123143917_GIS_001_NenDuLieuKhongGian') THEN
    CREATE TABLE geo.geometry_version (
        geometry_id uuid NOT NULL,
        project_id uuid NOT NULL,
        object_kind text NOT NULL,
        object_id uuid NOT NULL,
        kind text NOT NULL,
        source_crs text NOT NULL,
        source_east double precision NOT NULL,
        source_north double precision NOT NULL,
        elevation double precision,
        elevation_type text,
        vertical_datum text,
        accuracy_m double precision,
        method text NOT NULL,
        source_doc text NOT NULL,
        source_date timestamp with time zone,
        horizontal_datum text,
        wgs84_lon double precision,
        wgs84_lat double precision,
        transform_note text,
        transform_revision text,
        effective_from timestamp with time zone NOT NULL,
        effective_to timestamp with time zone,
        recorded_at timestamp with time zone NOT NULL,
        superseded_at timestamp with time zone,
        revision integer NOT NULL,
        status text NOT NULL,
        created_by text NOT NULL,
        approved_by text,
        approved_at timestamp with time zone,
        note text,
        import_batch_id uuid,
        CONSTRAINT pk_geometry_version PRIMARY KEY (geometry_id),
        CONSTRAINT ck_geometry_elevation_type CHECK (elevation_type IS NULL OR elevation_type IN ('ENGINEERING','ELLIPSOIDAL')),
        CONSTRAINT ck_geometry_interval CHECK (effective_to IS NULL OR effective_to > effective_from),
        CONSTRAINT ck_geometry_kind CHECK (kind IN ('DESIGN','AS_BUILT')),
        CONSTRAINT ck_geometry_object_kind CHECK (object_kind IN ('PROJECT','STATION','POINT')),
        CONSTRAINT ck_geometry_status CHECK (status IN ('DRAFT','APPROVED','REJECTED')),
        CONSTRAINT ck_geometry_wgs84 CHECK ((wgs84_lon IS NULL) = (wgs84_lat IS NULL) AND (wgs84_lon IS NULL OR (wgs84_lon BETWEEN -180 AND 180 AND wgs84_lat BETWEEN -90 AND 90))),
        CONSTRAINT fk_geometry_version_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123143917_GIS_001_NenDuLieuKhongGian') THEN
    CREATE TABLE geo.import_batch (
        batch_id uuid NOT NULL,
        project_id uuid NOT NULL,
        format text NOT NULL,
        file_name text NOT NULL,
        content bytea NOT NULL,
        sha256 text NOT NULL,
        status text NOT NULL,
        preview jsonb NOT NULL,
        row_count integer NOT NULL,
        error_count integer NOT NULL,
        created_by text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        confirmed_by text,
        confirmed_at timestamp with time zone,
        CONSTRAINT pk_import_batch PRIMARY KEY (batch_id),
        CONSTRAINT ck_import_format CHECK (format IN ('CSV','GEOJSON')),
        CONSTRAINT ck_import_status CHECK (status IN ('PREVIEW','CONFIRMED','DISCARDED')),
        CONSTRAINT fk_import_batch_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123143917_GIS_001_NenDuLieuKhongGian') THEN
    CREATE TABLE geo.local_crs (
        code text NOT NULL,
        name text NOT NULL,
        proj_definition text NOT NULL,
        source_doc text NOT NULL,
        verification_note text,
        status text NOT NULL,
        created_by text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        approved_by text,
        approved_at timestamp with time zone,
        CONSTRAINT pk_local_crs PRIMARY KEY (code),
        CONSTRAINT ck_local_crs_status CHECK (status IN ('DRAFT','APPROVED','REJECTED'))
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123143917_GIS_001_NenDuLieuKhongGian') THEN
    CREATE INDEX ix_depth_position_point_id_measured_depth_m ON geo.depth_position (point_id, measured_depth_m);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123143917_GIS_001_NenDuLieuKhongGian') THEN
    CREATE INDEX ix_depth_position_sensor_id ON geo.depth_position (sensor_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123143917_GIS_001_NenDuLieuKhongGian') THEN
    CREATE INDEX ix_geometry_version_project_id_object_kind_object_id ON geo.geometry_version (project_id, object_kind, object_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123143917_GIS_001_NenDuLieuKhongGian') THEN
    CREATE INDEX ix_geometry_version_project_id_wgs84_lon_wgs84_lat ON geo.geometry_version (project_id, wgs84_lon, wgs84_lat);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123143917_GIS_001_NenDuLieuKhongGian') THEN
    CREATE INDEX ix_import_batch_project_id_created_at ON geo.import_batch (project_id, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123143917_GIS_001_NenDuLieuKhongGian') THEN

    ALTER TABLE geo.geometry_version ADD CONSTRAINT ex_geometry_approved_no_overlap EXCLUDE USING gist (
      object_kind WITH =, object_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&) WHERE (status = 'APPROVED' AND superseded_at IS NULL);
    ALTER TABLE geo.depth_position ADD CONSTRAINT ex_depth_approved_no_overlap EXCLUDE USING gist (
      sensor_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&) WHERE (status = 'APPROVED' AND superseded_at IS NULL);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123143917_GIS_001_NenDuLieuKhongGian') THEN

    ALTER TABLE geo.geometry_version ADD COLUMN geom geometry(Point, 4326)
      GENERATED ALWAYS AS (CASE WHEN wgs84_lon IS NULL THEN NULL ELSE ST_SetSRID(ST_MakePoint(wgs84_lon, wgs84_lat), 4326) END) STORED;
    CREATE INDEX ix_geometry_version_geom ON geo.geometry_version USING gist (geom);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123143917_GIS_001_NenDuLieuKhongGian') THEN

    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT USAGE ON SCHEMA geo TO aito_app;
        GRANT SELECT, INSERT, UPDATE ON geo.local_crs, geo.geometry_version, geo.depth_position, geo.import_batch TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261123143917_GIS_001_NenDuLieuKhongGian') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261123143917_GIS_001_NenDuLieuKhongGian', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124022449_G3_002_SoDangKyCongThuc') THEN
    ALTER TABLE eng.zero_reading ADD barometer_at_zero double precision;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124022449_G3_002_SoDangKyCongThuc') THEN
    ALTER TABLE eng.zero_reading ADD barometer_unit text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124022449_G3_002_SoDangKyCongThuc') THEN
    ALTER TABLE eng.zero_reading ADD zero_kind text NOT NULL DEFAULT 'FIELD';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124022449_G3_002_SoDangKyCongThuc') THEN
    ALTER TABLE eng.calibration_version ADD coefficient_units jsonb;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124022449_G3_002_SoDangKyCongThuc') THEN
    UPDATE eng.sensor_profile SET allowed_methods = ARRAY['VW_BGK_LINEAR','VW_BGK_POLY2','VW_LINEAR','VW_POLY2']::text[]
    WHERE code = 'BGK_4500SV';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124022449_G3_002_SoDangKyCongThuc') THEN
    UPDATE eng.sensor_profile SET allowed_methods = ARRAY['VW_GEOSITER_CRACK_LINEAR','VW_LINEAR','VW_POLY2']::text[]
    WHERE code = 'GEOSITER_VW_CRACK';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124022449_G3_002_SoDangKyCongThuc') THEN
    INSERT INTO eng.sensor_profile (code, allowed_methods, manufacturer, model_code, notes, sensor_group, source_doc, status, verification_level)
    VALUES ('ANALOG_4_20MA', ARRAY['ANALOG_CURRENT_4_20']::text[], 'Nhiều hãng', 'Transmitter 4–20 mA', '4 mA không mặc nhiên là 0 kỹ thuật; lỗi vòng theo NAMUR NE43 hoặc dải hãng.', 'ANALOG', 'SENSOR_ENGINE R01 F-024', 'VERIFIED', 2);
    INSERT INTO eng.sensor_profile (code, allowed_methods, manufacturer, model_code, notes, sensor_group, source_doc, status, verification_level)
    VALUES ('ANALOG_VOLTAGE', ARRAY['ANALOG_VOLTAGE']::text[], 'Nhiều hãng', 'Transmitter điện áp', 'Kiểm chuỗi đơn vị mV/V.', 'ANALOG', 'SENSOR_ENGINE R01 F-025', 'VERIFIED', 2);
    INSERT INTO eng.sensor_profile (code, allowed_methods, manufacturer, model_code, notes, sensor_group, source_doc, status, verification_level)
    VALUES ('ENCARDIO_EDS20V', ARRAY['VW_LINEAR']::text[], 'Encardio Rite', 'EDS-20V-E Strain Gauge', 'GF theo Hz² → DigitScale = 1; theo digit → mặc định.', 'VW-SG', 'SENSOR_ENGINE R01 F-020', 'VERIFIED', 2);
    INSERT INTO eng.sensor_profile (code, allowed_methods, manufacturer, model_code, notes, sensor_group, source_doc, status, verification_level)
    VALUES ('ENCARDIO_ELC31V', ARRAY['VW_LINEAR','VW_POLY2']::text[], 'Encardio Rite', 'ELC-31V Load Cell', 'Hệ số theo hồ sơ AITOGY thiết lập.', 'VW-LC', 'SENSOR_ENGINE R01 F-023', 'VERIFIED', 2);
    INSERT INTO eng.sensor_profile (code, allowed_methods, manufacturer, model_code, notes, sensor_group, source_doc, status, verification_level)
    VALUES ('ENCARDIO_EPP30V', ARRAY['VW_LINEAR','VW_POLY2']::text[], 'Encardio Rite', 'EPP-30V Piezometer', 'Hệ số theo hồ sơ AITOGY thiết lập.', 'VW-PZ', 'SENSOR_ENGINE R01 F-022', 'VERIFIED', 2);
    INSERT INTO eng.sensor_profile (code, allowed_methods, manufacturer, model_code, notes, sensor_group, source_doc, status, verification_level)
    VALUES ('GEOKON_4000', ARRAY['VW_LINEAR','VW_CONCRETE_STRAIN']::text[], 'Geokon', '4000/4050 VW Strain Gauge', 'Số đọc theo chế độ hãng → đặt DigitScale cho đúng; CF2 theo bê tông thực tế.', 'VW-SG', 'SENSOR_ENGINE R01 F-006/007 (Geokon 4000 manual)', 'VERIFIED', 2);
    INSERT INTO eng.sensor_profile (code, allowed_methods, manufacturer, model_code, notes, sensor_group, source_doc, status, verification_level)
    VALUES ('GEOKON_4420', ARRAY['VW_GEOKON_4420_KR','VW_LINEAR','VW_POLY2']::text[], 'Geokon', '4420 Crackmeter', 'M, B theo dải hành trình model.', 'VW-JM', 'SENSOR_ENGINE R01 F-009/010/011 (Geokon 4420 manual)', 'VERIFIED', 2);
    INSERT INTO eng.sensor_profile (code, allowed_methods, manufacturer, model_code, notes, sensor_group, source_doc, status, verification_level)
    VALUES ('GEOKON_4500', ARRAY['VW_LINEAR','VW_POLY2']::text[], 'Geokon', '4500 VW Piezometer', 'Khí áp UNVENTED_DELTA cho loại kín; vented không trừ.', 'VW-PZ', 'SENSOR_ENGINE R01 F-002/003/004 (Geokon 4500 manual)', 'VERIFIED', 2);
    INSERT INTO eng.sensor_profile (code, allowed_methods, manufacturer, model_code, notes, sensor_group, source_doc, status, verification_level)
    VALUES ('GEOKON_4800', ARRAY['VW_LINEAR','VW_POLY2']::text[], 'Geokon', '4800 Earth Pressure Cell', 'Áp lực tổng; không tự suy ra áp lực hữu hiệu.', 'VW-EP', 'SENSOR_ENGINE R01 F-005 (Geokon 4800 manual)', 'VERIFIED', 2);
    INSERT INTO eng.sensor_profile (code, allowed_methods, manufacturer, model_code, notes, sensor_group, source_doc, status, verification_level)
    VALUES ('GEOSITER_EP', ARRAY['VW_LINEAR_KB']::text[], 'Geositer', 'Earth Pressure Cell', 'Nhãn K/b theo chứng chỉ; đơn vị b theo chứng chỉ.', 'VW-EP', 'SENSOR_ENGINE R01 F-014', 'VERIFIED', 2);
    INSERT INTO eng.sensor_profile (code, allowed_methods, manufacturer, model_code, notes, sensor_group, source_doc, status, verification_level)
    VALUES ('GEOSITER_GS_P01', ARRAY['VW_LINEAR','VW_POLY2']::text[], 'Geositer', 'GS-P01 Piezometer', 'Tuyến tính và đa thức loại trừ nhau (SE-ICD-021).', 'VW-PZ', 'SENSOR_ENGINE R01 F-012/013', 'VERIFIED', 2);
    INSERT INTO eng.sensor_profile (code, allowed_methods, manufacturer, model_code, notes, sensor_group, source_doc, status, verification_level)
    VALUES ('GEOSITER_RSM01', ARRAY['VW_LINEAR_KB_REVERSED']::text[], 'Geositer', 'GS-RSM01 Rebar Strain Meter', 'Lực dọc N = K(F0−Fi)+b(Ti−T0) – chiều ngược; ứng suất cần diện tích thực.', 'VW-RB', 'SENSOR_ENGINE R01 F-017', 'VERIFIED', 2);
    INSERT INTO eng.sensor_profile (code, allowed_methods, manufacturer, model_code, notes, sensor_group, source_doc, status, verification_level)
    VALUES ('GEOSITER_SG02', ARRAY['VW_LINEAR']::text[], 'Geositer', 'GS-SG02 Embedment Strain Gauge', NULL, 'VW-SG', 'SENSOR_ENGINE R01 F-016', 'VERIFIED', 2);
    INSERT INTO eng.sensor_profile (code, allowed_methods, manufacturer, model_code, notes, sensor_group, source_doc, status, verification_level)
    VALUES ('GEOSITER_VWJM01', ARRAY['VW_LINEAR','VW_POLY2']::text[], 'Geositer', 'GS-VWJM01 Joint Meter', NULL, 'VW-JM', 'SENSOR_ENGINE R01 F-015', 'VERIFIED', 2);
    INSERT INTO eng.sensor_profile (code, allowed_methods, manufacturer, model_code, notes, sensor_group, source_doc, status, verification_level)
    VALUES ('THERMISTOR_SH', ARRAY['THERMISTOR_SH']::text[], 'Nhiều hãng', 'Thermistor (Steinhart-Hart)', 'A/B/C đúng loại nhiệt điện trở; datalogger đã trả °C thì không dùng.', 'THERMISTOR', 'SENSOR_ENGINE R01 F-021', 'VERIFIED', 2);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124022449_G3_002_SoDangKyCongThuc') THEN
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('kΩ', 'resistance', 'kiloohm', 'kilôôm', 1000.0, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('µA', 'current', 'microampere', 'micrôampe', 9.9999999999999995E-07, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('µε', 'strain', 'microstrain', 'micrô biến dạng', 9.9999999999999995E-07, 0.0);
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('Ω', 'resistance', 'ohm', 'ôm', 1.0, 0.0);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124022449_G3_002_SoDangKyCongThuc') THEN
    ALTER TABLE eng.zero_reading ADD CONSTRAINT ck_zero_barometer CHECK ((barometer_at_zero IS NULL) = (barometer_unit IS NULL));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124022449_G3_002_SoDangKyCongThuc') THEN
    ALTER TABLE eng.zero_reading ADD CONSTRAINT ck_zero_kind CHECK (zero_kind IN ('FACTORY','FIELD'));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124022449_G3_002_SoDangKyCongThuc') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261124022449_G3_002_SoDangKyCongThuc', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'alm') THEN
            CREATE SCHEMA alm;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN
    CREATE TABLE alm.episode (
        episode_id uuid NOT NULL,
        project_id uuid NOT NULL,
        measurement_id uuid NOT NULL,
        rule_id uuid NOT NULL,
        status text NOT NULL,
        level_rank integer NOT NULL,
        level_code text NOT NULL,
        level_label text NOT NULL,
        opened_at timestamp with time zone NOT NULL,
        opened_reading_key text NOT NULL,
        detected_at timestamp with time zone NOT NULL,
        last_value double precision,
        last_limit double precision,
        unit text NOT NULL,
        last_measured_at timestamp with time zone NOT NULL,
        last_received_at timestamp with time zone NOT NULL,
        peak_value double precision,
        cleared_at timestamp with time zone,
        cleared_reading_key text,
        transition_count integer NOT NULL,
        CONSTRAINT pk_episode PRIMARY KEY (episode_id),
        CONSTRAINT ck_episode_status CHECK (status IN ('ACTIVE','CLEARED'))
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN
    CREATE TABLE alm.evaluation (
        evaluation_id uuid NOT NULL,
        project_id uuid NOT NULL,
        measurement_id uuid NOT NULL,
        rule_id uuid NOT NULL,
        rule_revision integer NOT NULL,
        reading_key text NOT NULL,
        result_version integer NOT NULL,
        source text NOT NULL,
        measured_at timestamp with time zone NOT NULL,
        received_at timestamp with time zone NOT NULL,
        value double precision,
        unit text,
        quality text NOT NULL,
        state text NOT NULL,
        level text,
        compared double precision,
        "limit" double precision,
        reason text NOT NULL,
        historical_only boolean NOT NULL,
        evaluated_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_evaluation PRIMARY KEY (evaluation_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN
    CREATE TABLE alm.measurement_state (
        measurement_id uuid NOT NULL,
        project_id uuid NOT NULL,
        tracker jsonb NOT NULL,
        open_episode_id uuid,
        last_live_measured_at timestamp with time zone,
        last_live_state text,
        last_value double precision,
        last_calibration_id uuid,
        last_zero_id uuid,
        watermark timestamp with time zone NOT NULL,
        updated_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_measurement_state PRIMARY KEY (measurement_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN
    CREATE TABLE alm.notification (
        notification_id uuid NOT NULL,
        project_id uuid NOT NULL,
        episode_id uuid NOT NULL,
        transition_id uuid NOT NULL,
        channel text NOT NULL,
        state text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_notification PRIMARY KEY (notification_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN
    CREATE TABLE alm.read_receipt (
        episode_id uuid NOT NULL,
        account_id uuid NOT NULL,
        read_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_read_receipt PRIMARY KEY (episode_id, account_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN
    CREATE TABLE alm.threshold_rule (
        rule_id uuid NOT NULL,
        rule_key uuid NOT NULL,
        revision integer NOT NULL,
        project_id uuid NOT NULL,
        measurement_id uuid NOT NULL,
        unit text NOT NULL,
        phase text,
        levels jsonb NOT NULL,
        source_document text,
        status text NOT NULL,
        effective_from timestamp with time zone NOT NULL,
        effective_to timestamp with time zone,
        created_by text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        approved_by text,
        approved_at timestamp with time zone,
        note text,
        revoked_reason text,
        CONSTRAINT pk_threshold_rule PRIMARY KEY (rule_id),
        CONSTRAINT ck_rule_interval CHECK (effective_to IS NULL OR effective_to > effective_from),
        CONSTRAINT ck_rule_status CHECK (status IN ('ACTIVE','REVOKED','SUPERSEDED')),
        CONSTRAINT fk_threshold_rule_measurements_measurement_id FOREIGN KEY (measurement_id) REFERENCES core.measurement (measurement_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN
    CREATE TABLE alm.transition (
        transition_id uuid NOT NULL,
        episode_id uuid NOT NULL,
        seq integer NOT NULL,
        from_rank integer NOT NULL,
        to_rank integer NOT NULL,
        from_level text,
        to_level text,
        changed_at timestamp with time zone NOT NULL,
        detected_at timestamp with time zone NOT NULL,
        cause_reading_key text NOT NULL,
        rule_id uuid NOT NULL,
        rule_revision integer NOT NULL,
        value double precision,
        "limit" double precision,
        CONSTRAINT pk_transition PRIMARY KEY (transition_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN
    CREATE INDEX ix_episode_project_id_status_last_measured_at ON alm.episode (project_id, status, last_measured_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN
    CREATE UNIQUE INDEX ux_episode_one_active ON alm.episode (measurement_id) WHERE status = 'ACTIVE';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN
    CREATE INDEX ix_evaluation_measurement_id_measured_at ON alm.evaluation (measurement_id, measured_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN
    CREATE UNIQUE INDEX ix_evaluation_rule_id_reading_key_result_version ON alm.evaluation (rule_id, reading_key, result_version);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN
    CREATE UNIQUE INDEX ix_notification_transition_id_channel ON alm.notification (transition_id, channel);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN
    CREATE INDEX ix_threshold_rule_measurement_id ON alm.threshold_rule (measurement_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN
    CREATE INDEX ix_threshold_rule_project_id_measurement_id ON alm.threshold_rule (project_id, measurement_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN
    CREATE UNIQUE INDEX ix_threshold_rule_rule_key_revision ON alm.threshold_rule (rule_key, revision);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN
    CREATE UNIQUE INDEX ix_transition_episode_id_seq ON alm.transition (episode_id, seq);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN

    ALTER TABLE alm.threshold_rule
      ADD CONSTRAINT ex_threshold_rule_no_overlap EXCLUDE USING gist (
        measurement_id WITH =, (COALESCE(phase, '')) WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&
      ) WHERE (status = 'ACTIVE');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN

    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT USAGE ON SCHEMA alm TO aito_app;
        GRANT SELECT, INSERT, UPDATE ON alm.threshold_rule, alm.measurement_state, alm.episode, alm.notification TO aito_app;
        GRANT SELECT, INSERT ON alm.evaluation, alm.transition, alm.read_receipt TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124050534_ALM_001_CanhBaoVuotNguong') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261124050534_ALM_001_CanhBaoVuotNguong', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124051751_ANA_001_PhanTichQA') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'ana') THEN
            CREATE SCHEMA ana;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124051751_ANA_001_PhanTichQA') THEN
    CREATE TABLE ana.analysis_run (
        run_id uuid NOT NULL,
        project_id uuid NOT NULL,
        measurement_id uuid NOT NULL,
        "from" timestamp with time zone NOT NULL,
        "to" timestamp with time zone NOT NULL,
        data_cutoff timestamp with time zone NOT NULL,
        method_version text NOT NULL,
        params jsonb NOT NULL,
        input_fingerprint text NOT NULL,
        status text NOT NULL,
        created_by text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        result jsonb NOT NULL,
        CONSTRAINT pk_analysis_run PRIMARY KEY (run_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124051751_ANA_001_PhanTichQA') THEN
    CREATE TABLE ana.anomaly_case (
        case_id uuid NOT NULL,
        run_id uuid NOT NULL,
        project_id uuid NOT NULL,
        measurement_id uuid NOT NULL,
        kind text NOT NULL,
        onset_at timestamp with time zone NOT NULL,
        end_at timestamp with time zone,
        magnitude double precision,
        method text NOT NULL,
        confidence text NOT NULL,
        detail jsonb NOT NULL,
        CONSTRAINT pk_anomaly_case PRIMARY KEY (case_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124051751_ANA_001_PhanTichQA') THEN
    CREATE TABLE ana.anomaly_review (
        review_id uuid NOT NULL,
        case_id uuid NOT NULL,
        classification text NOT NULL,
        evidence jsonb NOT NULL,
        reason text NOT NULL,
        reviewed_by text NOT NULL,
        reviewed_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_anomaly_review PRIMARY KEY (review_id),
        CONSTRAINT ck_review_class CHECK (classification IN ('CAN_XAC_MINH','LOI_THIET_BI','DAO_DONG_BINH_THUONG','UNG_XU_THAT_GIAI_THICH_DUOC','UNG_XU_THAT_CHUA_GIAI_THICH_DUOC'))
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124051751_ANA_001_PhanTichQA') THEN
    CREATE INDEX ix_analysis_run_measurement_id_created_at ON ana.analysis_run (measurement_id, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124051751_ANA_001_PhanTichQA') THEN
    CREATE UNIQUE INDEX ix_analysis_run_project_id_input_fingerprint ON ana.analysis_run (project_id, input_fingerprint);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124051751_ANA_001_PhanTichQA') THEN
    CREATE INDEX ix_anomaly_case_project_id_onset_at ON ana.anomaly_case (project_id, onset_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124051751_ANA_001_PhanTichQA') THEN
    CREATE INDEX ix_anomaly_case_run_id ON ana.anomaly_case (run_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124051751_ANA_001_PhanTichQA') THEN
    CREATE INDEX ix_anomaly_review_case_id_reviewed_at ON ana.anomaly_review (case_id, reviewed_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124051751_ANA_001_PhanTichQA') THEN

    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT USAGE ON SCHEMA ana TO aito_app;
        GRANT SELECT, INSERT ON ana.analysis_run, ana.anomaly_case, ana.anomaly_review TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124051751_ANA_001_PhanTichQA') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261124051751_ANA_001_PhanTichQA', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124054530_MNT_001_BaoTri') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'mnt') THEN
            CREATE SCHEMA mnt;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124054530_MNT_001_BaoTri') THEN
    CREATE TABLE mnt.evidence (
        evidence_id uuid NOT NULL,
        work_order_id uuid NOT NULL,
        project_id uuid NOT NULL,
        kind text NOT NULL,
        file_name text NOT NULL,
        content_type text NOT NULL,
        size bigint NOT NULL,
        sha256 text NOT NULL,
        content bytea NOT NULL,
        captured_at timestamp with time zone,
        uploaded_at timestamp with time zone NOT NULL,
        uploaded_by text NOT NULL,
        note text,
        CONSTRAINT pk_evidence PRIMARY KEY (evidence_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124054530_MNT_001_BaoTri') THEN
    CREATE TABLE mnt.plan (
        plan_id uuid NOT NULL,
        project_id uuid NOT NULL,
        target_kind text NOT NULL,
        target_id uuid,
        target_label text NOT NULL,
        category text NOT NULL,
        interval_days integer NOT NULL,
        interval_source text NOT NULL,
        start_date date NOT NULL,
        last_completed date,
        assignee text,
        enabled boolean NOT NULL,
        version integer NOT NULL,
        created_by text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_plan PRIMARY KEY (plan_id),
        CONSTRAINT ck_plan_interval CHECK (interval_days BETWEEN 1 AND 3660)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124054530_MNT_001_BaoTri') THEN
    CREATE TABLE mnt.work_order (
        work_order_id uuid NOT NULL,
        project_id uuid NOT NULL,
        code text NOT NULL,
        target_kind text NOT NULL,
        target_id uuid,
        target_label text NOT NULL,
        target_serial text,
        point_id uuid,
        source_kind text,
        source_id uuid,
        plan_id uuid,
        idempotency_key text NOT NULL,
        category text NOT NULL,
        priority text NOT NULL,
        reason text NOT NULL,
        due_at timestamp with time zone,
        actual_from timestamp with time zone,
        actual_to timestamp with time zone,
        status text NOT NULL,
        assignee text,
        actions text,
        result text,
        cancel_reason text,
        before jsonb,
        after jsonb,
        checklist jsonb,
        impact jsonb,
        return_to_service jsonb,
        firmware_before text,
        firmware_after text,
        version integer NOT NULL,
        created_by text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        updated_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_work_order PRIMARY KEY (work_order_id),
        CONSTRAINT ck_wo_status CHECK (status IN ('CAN_THUC_HIEN','DANG_THUC_HIEN','HOAN_THANH','DA_HUY'))
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124054530_MNT_001_BaoTri') THEN
    CREATE INDEX ix_evidence_work_order_id ON mnt.evidence (work_order_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124054530_MNT_001_BaoTri') THEN
    CREATE INDEX ix_plan_project_id ON mnt.plan (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124054530_MNT_001_BaoTri') THEN
    CREATE UNIQUE INDEX ix_work_order_project_id_code ON mnt.work_order (project_id, code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124054530_MNT_001_BaoTri') THEN
    CREATE UNIQUE INDEX ix_work_order_project_id_idempotency_key ON mnt.work_order (project_id, idempotency_key);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124054530_MNT_001_BaoTri') THEN
    CREATE INDEX ix_work_order_project_id_status_due_at ON mnt.work_order (project_id, status, due_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124054530_MNT_001_BaoTri') THEN
    CREATE INDEX ix_work_order_target_id ON mnt.work_order (target_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124054530_MNT_001_BaoTri') THEN

    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT USAGE ON SCHEMA mnt TO aito_app;
        GRANT SELECT, INSERT, UPDATE ON mnt.plan, mnt.work_order TO aito_app;
        GRANT SELECT, INSERT ON mnt.evidence TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124054530_MNT_001_BaoTri') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261124054530_MNT_001_BaoTri', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124083100_SETUP_001') THEN
    ALTER TABLE eng.zero_reading ADD element_id uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124083100_SETUP_001') THEN
    ALTER TABLE core.physical_sensor ADD range_max double precision;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124083100_SETUP_001') THEN
    ALTER TABLE core.physical_sensor ADD range_min double precision;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124083100_SETUP_001') THEN
    ALTER TABLE core.physical_sensor ADD range_unit text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124083100_SETUP_001') THEN
    ALTER TABLE core.physical_sensor ADD sensor_type_code text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124083100_SETUP_001') THEN
    ALTER TABLE eng.formula_version ADD element_id uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124083100_SETUP_001') THEN
    ALTER TABLE eng.calibration_version ADD element_id uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124083100_SETUP_001') THEN

    ALTER TABLE eng.calibration_version DROP CONSTRAINT IF EXISTS ex_calibration_approved_no_overlap;
    ALTER TABLE eng.calibration_version ADD CONSTRAINT ex_calibration_approved_no_overlap EXCLUDE USING gist (
      sensor_id WITH =, (COALESCE(element_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&)
      WHERE (status = 'APPROVED' AND superseded_at IS NULL);
    ALTER TABLE eng.zero_reading DROP CONSTRAINT IF EXISTS ex_zero_approved_no_overlap;
    ALTER TABLE eng.zero_reading ADD CONSTRAINT ex_zero_approved_no_overlap EXCLUDE USING gist (
      sensor_id WITH =, (COALESCE(element_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&)
      WHERE (status = 'APPROVED' AND superseded_at IS NULL);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124083100_SETUP_001') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261124083100_SETUP_001', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    DROP INDEX core.ix_project_customer_id_code;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    DROP INDEX core.ix_physical_sensor_manufacturer_model_code_serial_number;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    DROP INDEX core.ix_monitoring_point_project_id_code;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    DROP INDEX core.ix_measurement_project_id_code;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    DROP INDEX core.ix_datalogger_manufacturer_model_code_serial_number;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    DROP INDEX core.ix_customer_code;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    DROP INDEX ana.ix_analysis_run_project_id_input_fingerprint;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    DROP INDEX auth.ix_account_email;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    ALTER TABLE mnt.work_order ADD deleted_at timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    ALTER TABLE core.project ADD deleted_at timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    ALTER TABLE mnt.plan ADD deleted_at timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    ALTER TABLE core.physical_sensor ADD deleted_at timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    ALTER TABLE core.monitoring_point ADD deleted_at timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    ALTER TABLE core.measurement ADD deleted_at timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    ALTER TABLE core.datalogger ADD deleted_at timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    ALTER TABLE core.customer ADD deleted_at timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    ALTER TABLE ana.analysis_run ADD deleted_at timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    ALTER TABLE auth.account ADD deleted_at timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    CREATE TABLE ops.trash_item (
        trash_id uuid NOT NULL,
        project_id uuid,
        kind text NOT NULL,
        object_id uuid NOT NULL,
        label text NOT NULL,
        parent_trash_id uuid,
        snapshot jsonb,
        deleted_at timestamp with time zone NOT NULL,
        deleted_by text NOT NULL,
        restored_at timestamp with time zone,
        restored_by text,
        purged_at timestamp with time zone,
        purged_by text,
        backup_file text,
        CONSTRAINT pk_trash_item PRIMARY KEY (trash_id),
        CONSTRAINT ck_trash_kind CHECK (kind IN ('CUSTOMER','PROJECT','ACCOUNT','DATALOGGER','SENSOR','WORK_ORDER','MAINTENANCE_PLAN','ANALYSIS_RUN'))
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    CREATE UNIQUE INDEX ix_project_customer_id_code ON core.project (customer_id, code) WHERE deleted_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    CREATE UNIQUE INDEX ix_physical_sensor_manufacturer_model_code_serial_number ON core.physical_sensor (manufacturer, model_code, serial_number) WHERE deleted_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    CREATE UNIQUE INDEX ix_monitoring_point_project_id_code ON core.monitoring_point (project_id, code) WHERE deleted_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    CREATE UNIQUE INDEX ix_measurement_project_id_code ON core.measurement (project_id, code) WHERE deleted_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    CREATE UNIQUE INDEX ix_datalogger_manufacturer_model_code_serial_number ON core.datalogger (manufacturer, model_code, serial_number) WHERE deleted_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    CREATE UNIQUE INDEX ix_customer_code ON core.customer (code) WHERE deleted_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    CREATE UNIQUE INDEX ix_analysis_run_project_id_input_fingerprint ON ana.analysis_run (project_id, input_fingerprint) WHERE deleted_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    CREATE UNIQUE INDEX ix_account_email ON auth.account (email) WHERE deleted_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    CREATE INDEX ix_trash_item_kind_object_id ON ops.trash_item (kind, object_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    CREATE INDEX ix_trash_item_project_id_deleted_at ON ops.trash_item (project_id, deleted_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    -- Xóa vĩnh viễn (QĐ chủ dự án 24/11/2026, 2a): xóa HẲN một đối tượng cùng mọi thứ thuộc về nó, kể cả số liệu đo trong PostgreSQL.
    -- Trả về bản sao lưu (jsonb: mọi dòng đã xóa theo bảng) + danh sách phép đo để lớp ứng dụng xóa tiếp trong ClickHouse.
    -- Ứng dụng GHI TỆP SAO LƯU rồi mới cam kết giao dịch → không bao giờ xóa mà chưa sao lưu được.
    -- SECURITY DEFINER + session_replication_role=replica: vượt các trigger "bất biến" của sổ mẫu/nhật ký lô CHỈ trong hàm này;
    -- thứ tự xóa con → cha nên không để lại dòng mồ côi. Nhật ký kiểm toán (ops.audit_event) KHÔNG xóa.
    CREATE OR REPLACE FUNCTION ops.xoa_vinh_vien(p_kind text, p_id uuid) RETURNS jsonb
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
    DECLARE
      v_backup jsonb := '{}'::jsonb;
      v_rows jsonb;
      r record;
    BEGIN
      IF p_kind NOT IN ('CUSTOMER','PROJECT','ACCOUNT','DATALOGGER','SENSOR','WORK_ORDER','MAINTENANCE_PLAN','ANALYSIS_RUN') THEN
        RAISE EXCEPTION 'Loại không hợp lệ: %', p_kind USING ERRCODE = 'check_violation';
      END IF;
      SET LOCAL session_replication_role = replica;

      DROP TABLE IF EXISTS xvv_customer, xvv_project, xvv_account, xvv_logger, xvv_channel, xvv_station, xvv_point, xvv_meas, xvv_sensor,
        xvv_element, xvv_formula, xvv_rule, xvv_episode, xvv_run, xvv_case, xvv_wo, xvv_plan, xvv_source, xvv_batch, xvv_identity;
      CREATE TEMP TABLE xvv_customer(id uuid PRIMARY KEY) ON COMMIT DROP;  CREATE TEMP TABLE xvv_project(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_account(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_logger(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_channel(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_station(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_point(id uuid PRIMARY KEY) ON COMMIT DROP;     CREATE TEMP TABLE xvv_meas(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_sensor(id uuid PRIMARY KEY) ON COMMIT DROP;    CREATE TEMP TABLE xvv_element(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_formula(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_rule(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_episode(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_run(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_case(id uuid PRIMARY KEY) ON COMMIT DROP;      CREATE TEMP TABLE xvv_wo(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_plan(id uuid PRIMARY KEY) ON COMMIT DROP;      CREATE TEMP TABLE xvv_source(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_batch(id uuid PRIMARY KEY) ON COMMIT DROP;     CREATE TEMP TABLE xvv_identity(id uuid PRIMARY KEY) ON COMMIT DROP;

      -- ---------------------------------------------------------------- 1. tập đối tượng theo loại
      IF p_kind = 'CUSTOMER' THEN
        INSERT INTO xvv_customer VALUES (p_id);
        INSERT INTO xvv_project SELECT project_id FROM core.project WHERE customer_id = p_id;
        INSERT INTO xvv_account SELECT account_id FROM auth.account WHERE customer_id = p_id;
      ELSIF p_kind = 'PROJECT' THEN
        INSERT INTO xvv_project VALUES (p_id);
      ELSIF p_kind = 'ACCOUNT' THEN
        INSERT INTO xvv_account VALUES (p_id);
      ELSIF p_kind = 'SENSOR' THEN
        INSERT INTO xvv_point VALUES (p_id);
      ELSIF p_kind = 'DATALOGGER' THEN
        INSERT INTO xvv_logger VALUES (p_id);
        INSERT INTO xvv_channel SELECT channel_id FROM core.physical_channel WHERE datalogger_id = p_id;
        -- chuỗi thô chỉ từng nối vào kênh của datalogger này và không thuộc cảm biến nào (khai báo cũ / số đọc chưa lắp cảm biến)
        INSERT INTO xvv_meas SELECT DISTINCT m.measurement_id FROM core.source_mapping_version mv JOIN core.measurement m ON m.measurement_id = mv.measurement_id
          WHERE mv.channel_id IN (SELECT id FROM xvv_channel) AND m.point_id IS NULL
            AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.measurement_id = m.measurement_id AND o.channel_id NOT IN (SELECT id FROM xvv_channel))
          ON CONFLICT DO NOTHING;
      ELSIF p_kind = 'WORK_ORDER' THEN
        INSERT INTO xvv_wo VALUES (p_id);
      ELSIF p_kind = 'MAINTENANCE_PLAN' THEN
        INSERT INTO xvv_plan VALUES (p_id);
        INSERT INTO xvv_wo SELECT work_order_id FROM mnt.work_order WHERE plan_id = p_id;
      ELSIF p_kind = 'ANALYSIS_RUN' THEN
        INSERT INTO xvv_run VALUES (p_id);
      END IF;

      -- ---------------------------------------------------------------- 2. bao đóng theo quan hệ
      INSERT INTO xvv_point SELECT point_id FROM core.monitoring_point WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_meas SELECT measurement_id FROM core.measurement WHERE project_id IN (SELECT id FROM xvv_project) OR point_id IN (SELECT id FROM xvv_point) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_station SELECT station_id FROM core.station WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_logger SELECT a.device_id FROM core.station_device_assignment a WHERE a.device_kind = 'DATALOGGER' AND a.station_id IN (SELECT id FROM xvv_station)
        AND NOT EXISTS (SELECT 1 FROM core.station_device_assignment o JOIN core.station s ON s.station_id = o.station_id
                        WHERE o.device_id = a.device_id AND s.project_id NOT IN (SELECT id FROM xvv_project)) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_channel SELECT channel_id FROM core.physical_channel WHERE datalogger_id IN (SELECT id FROM xvv_logger) ON CONFLICT DO NOTHING;
      -- serial cảm biến chỉ từng lắp tại các vị trí bị xóa
      INSERT INTO xvv_sensor SELECT DISTINCT i.sensor_id FROM core.installation_version i WHERE i.point_id IN (SELECT id FROM xvv_point)
        AND NOT EXISTS (SELECT 1 FROM core.installation_version o WHERE o.sensor_id = i.sensor_id AND o.point_id NOT IN (SELECT id FROM xvv_point)) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_element SELECT element_id FROM core.measurement_element WHERE sensor_id IN (SELECT id FROM xvv_sensor);
      INSERT INTO xvv_formula SELECT formula_id FROM eng.formula_version WHERE project_id IN (SELECT id FROM xvv_project) OR sensor_id IN (SELECT id FROM xvv_sensor)
        OR output_measurement_id IN (SELECT id FROM xvv_meas) OR frequency_measurement_id IN (SELECT id FROM xvv_meas) OR temperature_measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_rule SELECT rule_id FROM alm.threshold_rule WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_episode SELECT episode_id FROM alm.episode WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_run SELECT run_id FROM ana.analysis_run WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_case SELECT case_id FROM ana.anomaly_case WHERE run_id IN (SELECT id FROM xvv_run) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_plan SELECT plan_id FROM mnt.plan WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_wo SELECT work_order_id FROM mnt.work_order WHERE project_id IN (SELECT id FROM xvv_project) OR point_id IN (SELECT id FROM xvv_point)
        OR plan_id IN (SELECT id FROM xvv_plan) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_source SELECT DISTINCT signal_source_id FROM core.source_mapping_version
        WHERE measurement_id IN (SELECT id FROM xvv_meas) OR channel_id IN (SELECT id FROM xvv_channel) OR sensor_id IN (SELECT id FROM xvv_sensor);
      INSERT INTO xvv_source SELECT signal_source_id FROM core.signal_source WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_identity SELECT source_identity_id FROM core.source_identity WHERE project_id IN (SELECT id FROM xvv_project);
      INSERT INTO xvv_batch SELECT DISTINCT batch_id FROM ingest.sample_ledger WHERE measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_batch SELECT batch_id FROM ingest.batch_journal WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_account SELECT a.account_id FROM auth.account a WHERE a.customer_id IN (SELECT id FROM xvv_customer) ON CONFLICT DO NOTHING;

      -- ---------------------------------------------------------------- 3. sao lưu + xóa (con → cha)
      FOR r IN SELECT * FROM (VALUES
        (1,  'ana.anomaly_review',        'case_id IN (SELECT id FROM xvv_case)'),
        (2,  'ana.anomaly_case',          'case_id IN (SELECT id FROM xvv_case)'),
        (3,  'ana.analysis_run',          'run_id IN (SELECT id FROM xvv_run)'),
        (4,  'alm.read_receipt',          'episode_id IN (SELECT id FROM xvv_episode) OR account_id IN (SELECT id FROM xvv_account)'),
        (5,  'alm.notification',          'episode_id IN (SELECT id FROM xvv_episode) OR project_id IN (SELECT id FROM xvv_project)'),
        (6,  'alm.transition',            'episode_id IN (SELECT id FROM xvv_episode) OR rule_id IN (SELECT id FROM xvv_rule)'),
        (7,  'alm.episode',               'episode_id IN (SELECT id FROM xvv_episode)'),
        (8,  'alm.evaluation',            'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project) OR rule_id IN (SELECT id FROM xvv_rule)'),
        (9,  'alm.measurement_state',     'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project)'),
        (10, 'alm.threshold_rule',        'rule_id IN (SELECT id FROM xvv_rule)'),
        (11, 'eng.calculation_run',       'formula_id IN (SELECT id FROM xvv_formula) OR project_id IN (SELECT id FROM xvv_project)'),
        (12, 'eng.formula_watermark',     'formula_id IN (SELECT id FROM xvv_formula)'),
        (13, 'eng.formula_version',       'formula_id IN (SELECT id FROM xvv_formula)'),
        (14, 'eng.baseline_version',      'measurement_id IN (SELECT id FROM xvv_meas)'),
        (15, 'eng.calibration_version',   'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (16, 'eng.zero_reading',          'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (17, 'geo.depth_position',        'point_id IN (SELECT id FROM xvv_point) OR sensor_id IN (SELECT id FROM xvv_sensor) OR project_id IN (SELECT id FROM xvv_project)'),
        (18, 'geo.geometry_version',      'object_id IN (SELECT id FROM xvv_point) OR object_id IN (SELECT id FROM xvv_station) OR project_id IN (SELECT id FROM xvv_project)'),
        (19, 'geo.import_batch',          'project_id IN (SELECT id FROM xvv_project)'),
        (20, 'mnt.evidence',              'work_order_id IN (SELECT id FROM xvv_wo) OR project_id IN (SELECT id FROM xvv_project)'),
        (21, 'mnt.work_order',            'work_order_id IN (SELECT id FROM xvv_wo)'),
        (22, 'mnt.plan',                  'plan_id IN (SELECT id FROM xvv_plan)'),
        (23, 'ingest.sample_conflict',    'measurement_id IN (SELECT id FROM xvv_meas)'),
        (24, 'ingest.sample_ledger',      'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project)'),
        (25, 'ingest.outbox',             'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (26, 'ingest.sample_conflict',    'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (27, 'ingest.batch_journal',      'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (28, 'ingest.raw_artifact',       'project_id IN (SELECT id FROM xvv_project)'),
        (29, 'ingest.unregistered_device','project_id IN (SELECT id FROM xvv_project)'),
        (30, 'core.source_mapping_version','measurement_id IN (SELECT id FROM xvv_meas) OR channel_id IN (SELECT id FROM xvv_channel) OR sensor_id IN (SELECT id FROM xvv_sensor)'),
        (31, 'core.signal_source',        'signal_source_id IN (SELECT id FROM xvv_source) AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.signal_source_id = t.signal_source_id)'),
        (32, 'core.installation_version', 'point_id IN (SELECT id FROM xvv_point) OR sensor_id IN (SELECT id FROM xvv_sensor)'),
        (33, 'core.measurement_element',  'element_id IN (SELECT id FROM xvv_element)'),
        (34, 'core.physical_sensor',      'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (35, 'core.measurement',          'measurement_id IN (SELECT id FROM xvv_meas)'),
        (36, 'core.monitoring_point',     'point_id IN (SELECT id FROM xvv_point)'),
        (37, 'ops.collector_health',      'project_id IN (SELECT id FROM xvv_project)'),
        (38, 'ops.edge_diagnostic',       'project_id IN (SELECT id FROM xvv_project)'),
        (39, 'core.collector',            'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (40, 'core.source_identity',      'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (41, 'core.station_device_assignment', 'device_id IN (SELECT id FROM xvv_logger) OR station_id IN (SELECT id FROM xvv_station)'),
        (42, 'core.physical_channel',     'channel_id IN (SELECT id FROM xvv_channel)'),
        (43, 'core.datalogger',           'datalogger_id IN (SELECT id FROM xvv_logger)'),
        (44, 'core.station',              'station_id IN (SELECT id FROM xvv_station)'),
        (45, 'auth.project_grant',        'account_id IN (SELECT id FROM xvv_account) OR project_id IN (SELECT id FROM xvv_project)'),
        (46, 'auth.account',              'account_id IN (SELECT id FROM xvv_account)'),
        (47, 'core.project',              'project_id IN (SELECT id FROM xvv_project)'),
        (48, 'core.customer',             'customer_id IN (SELECT id FROM xvv_customer)')
      ) AS x(n, bang, dk) ORDER BY n
      LOOP
        EXECUTE format('SELECT coalesce(jsonb_agg(to_jsonb(t)), ''[]''::jsonb) FROM %s t WHERE %s', r.bang, r.dk) INTO v_rows;
        IF jsonb_array_length(v_rows) > 0 THEN
          EXECUTE format('DELETE FROM %s t WHERE %s', r.bang, r.dk);
          v_backup := jsonb_set(v_backup, ARRAY[r.bang], coalesce(v_backup -> r.bang, '[]'::jsonb) || v_rows);
        END IF;
      END LOOP;

      RETURN jsonb_build_object('kind', p_kind, 'id', p_id, 'at', now(), 'tables', v_backup,
        'measurements', (SELECT coalesce(jsonb_agg(id), '[]'::jsonb) FROM xvv_meas),
        'projects', (SELECT coalesce(jsonb_agg(id), '[]'::jsonb) FROM xvv_project));
    END $fn$;

    REVOKE ALL ON FUNCTION ops.xoa_vinh_vien(text, uuid) FROM PUBLIC;
    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT EXECUTE ON FUNCTION ops.xoa_vinh_vien(text, uuid) TO aito_app;
        GRANT SELECT, INSERT, UPDATE ON ops.trash_item TO aito_app;
        GRANT DELETE ON core.physical_channel TO aito_app; -- bớt kênh CHƯA từng dùng khi sửa datalogger
      END IF;
    END $$;

    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124091600_TRASH_001') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261124091600_TRASH_001', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124100348_TRASH_002') THEN
    ALTER TABLE ops.trash_item DROP CONSTRAINT ck_trash_kind;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124100348_TRASH_002') THEN
    ALTER TABLE ops.trash_item ADD CONSTRAINT ck_trash_kind CHECK (kind IN ('CUSTOMER','PROJECT','ACCOUNT','DATALOGGER','SENSOR','CHANNEL','WORK_ORDER','MAINTENANCE_PLAN','ANALYSIS_RUN'));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124100348_TRASH_002') THEN
    -- Xóa vĩnh viễn (QĐ chủ dự án 24/11/2026, 2a): xóa HẲN một đối tượng cùng mọi thứ thuộc về nó, kể cả số liệu đo trong PostgreSQL.
    -- Trả về bản sao lưu (jsonb: mọi dòng đã xóa theo bảng) + danh sách phép đo để lớp ứng dụng xóa tiếp trong ClickHouse.
    -- Ứng dụng GHI TỆP SAO LƯU rồi mới cam kết giao dịch → không bao giờ xóa mà chưa sao lưu được.
    -- SECURITY DEFINER + session_replication_role=replica: vượt các trigger "bất biến" của sổ mẫu/nhật ký lô CHỈ trong hàm này;
    -- thứ tự xóa con → cha nên không để lại dòng mồ côi. Nhật ký kiểm toán (ops.audit_event) KHÔNG xóa.
    CREATE OR REPLACE FUNCTION ops.xoa_vinh_vien(p_kind text, p_id uuid) RETURNS jsonb
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
    DECLARE
      v_backup jsonb := '{}'::jsonb;
      v_rows jsonb;
      r record;
    BEGIN
      IF p_kind NOT IN ('CUSTOMER','PROJECT','ACCOUNT','DATALOGGER','SENSOR','CHANNEL','WORK_ORDER','MAINTENANCE_PLAN','ANALYSIS_RUN') THEN
        RAISE EXCEPTION 'Loại không hợp lệ: %', p_kind USING ERRCODE = 'check_violation';
      END IF;
      SET LOCAL session_replication_role = replica;

      DROP TABLE IF EXISTS xvv_customer, xvv_project, xvv_account, xvv_logger, xvv_channel, xvv_station, xvv_point, xvv_meas, xvv_sensor,
        xvv_element, xvv_formula, xvv_rule, xvv_episode, xvv_run, xvv_case, xvv_wo, xvv_plan, xvv_source, xvv_batch, xvv_identity;
      CREATE TEMP TABLE xvv_customer(id uuid PRIMARY KEY) ON COMMIT DROP;  CREATE TEMP TABLE xvv_project(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_account(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_logger(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_channel(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_station(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_point(id uuid PRIMARY KEY) ON COMMIT DROP;     CREATE TEMP TABLE xvv_meas(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_sensor(id uuid PRIMARY KEY) ON COMMIT DROP;    CREATE TEMP TABLE xvv_element(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_formula(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_rule(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_episode(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_run(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_case(id uuid PRIMARY KEY) ON COMMIT DROP;      CREATE TEMP TABLE xvv_wo(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_plan(id uuid PRIMARY KEY) ON COMMIT DROP;      CREATE TEMP TABLE xvv_source(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_batch(id uuid PRIMARY KEY) ON COMMIT DROP;     CREATE TEMP TABLE xvv_identity(id uuid PRIMARY KEY) ON COMMIT DROP;

      -- ---------------------------------------------------------------- 1. tập đối tượng theo loại
      IF p_kind = 'CUSTOMER' THEN
        INSERT INTO xvv_customer VALUES (p_id);
        INSERT INTO xvv_project SELECT project_id FROM core.project WHERE customer_id = p_id;
        INSERT INTO xvv_account SELECT account_id FROM auth.account WHERE customer_id = p_id;
      ELSIF p_kind = 'PROJECT' THEN
        INSERT INTO xvv_project VALUES (p_id);
      ELSIF p_kind = 'ACCOUNT' THEN
        INSERT INTO xvv_account VALUES (p_id);
      ELSIF p_kind = 'SENSOR' THEN
        INSERT INTO xvv_point VALUES (p_id);
      ELSIF p_kind = 'DATALOGGER' THEN
        INSERT INTO xvv_logger VALUES (p_id);
        INSERT INTO xvv_channel SELECT channel_id FROM core.physical_channel WHERE datalogger_id = p_id;
        -- chuỗi thô chỉ từng nối vào kênh của datalogger này và không thuộc cảm biến nào (khai báo cũ / số đọc chưa lắp cảm biến)
        INSERT INTO xvv_meas SELECT DISTINCT m.measurement_id FROM core.source_mapping_version mv JOIN core.measurement m ON m.measurement_id = mv.measurement_id
          WHERE mv.channel_id IN (SELECT id FROM xvv_channel) AND m.point_id IS NULL
            AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.measurement_id = m.measurement_id AND o.channel_id NOT IN (SELECT id FROM xvv_channel))
          ON CONFLICT DO NOTHING;
      ELSIF p_kind = 'CHANNEL' THEN
        -- số đọc thô (không thuộc cảm biến) đã bị xóa khỏi kênh này và không từng nối kênh khác
        INSERT INTO xvv_meas SELECT DISTINCT m.measurement_id FROM core.source_mapping_version mv JOIN core.measurement m ON m.measurement_id = mv.measurement_id
          WHERE mv.channel_id = p_id AND m.point_id IS NULL AND m.deleted_at IS NOT NULL
            AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.measurement_id = m.measurement_id AND o.channel_id IS DISTINCT FROM p_id);
      ELSIF p_kind = 'WORK_ORDER' THEN
        INSERT INTO xvv_wo VALUES (p_id);
      ELSIF p_kind = 'MAINTENANCE_PLAN' THEN
        INSERT INTO xvv_plan VALUES (p_id);
        INSERT INTO xvv_wo SELECT work_order_id FROM mnt.work_order WHERE plan_id = p_id;
      ELSIF p_kind = 'ANALYSIS_RUN' THEN
        INSERT INTO xvv_run VALUES (p_id);
      END IF;

      -- ---------------------------------------------------------------- 2. bao đóng theo quan hệ
      INSERT INTO xvv_point SELECT point_id FROM core.monitoring_point WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_meas SELECT measurement_id FROM core.measurement WHERE project_id IN (SELECT id FROM xvv_project) OR point_id IN (SELECT id FROM xvv_point) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_station SELECT station_id FROM core.station WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_logger SELECT a.device_id FROM core.station_device_assignment a WHERE a.device_kind = 'DATALOGGER' AND a.station_id IN (SELECT id FROM xvv_station)
        AND NOT EXISTS (SELECT 1 FROM core.station_device_assignment o JOIN core.station s ON s.station_id = o.station_id
                        WHERE o.device_id = a.device_id AND s.project_id NOT IN (SELECT id FROM xvv_project)) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_channel SELECT channel_id FROM core.physical_channel WHERE datalogger_id IN (SELECT id FROM xvv_logger) ON CONFLICT DO NOTHING;
      -- serial cảm biến chỉ từng lắp tại các vị trí bị xóa
      INSERT INTO xvv_sensor SELECT DISTINCT i.sensor_id FROM core.installation_version i WHERE i.point_id IN (SELECT id FROM xvv_point)
        AND NOT EXISTS (SELECT 1 FROM core.installation_version o WHERE o.sensor_id = i.sensor_id AND o.point_id NOT IN (SELECT id FROM xvv_point)) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_element SELECT element_id FROM core.measurement_element WHERE sensor_id IN (SELECT id FROM xvv_sensor);
      INSERT INTO xvv_formula SELECT formula_id FROM eng.formula_version WHERE project_id IN (SELECT id FROM xvv_project) OR sensor_id IN (SELECT id FROM xvv_sensor)
        OR output_measurement_id IN (SELECT id FROM xvv_meas) OR frequency_measurement_id IN (SELECT id FROM xvv_meas) OR temperature_measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_rule SELECT rule_id FROM alm.threshold_rule WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_episode SELECT episode_id FROM alm.episode WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_run SELECT run_id FROM ana.analysis_run WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_case SELECT case_id FROM ana.anomaly_case WHERE run_id IN (SELECT id FROM xvv_run) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_plan SELECT plan_id FROM mnt.plan WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_wo SELECT work_order_id FROM mnt.work_order WHERE project_id IN (SELECT id FROM xvv_project) OR point_id IN (SELECT id FROM xvv_point)
        OR plan_id IN (SELECT id FROM xvv_plan) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_source SELECT DISTINCT signal_source_id FROM core.source_mapping_version
        WHERE measurement_id IN (SELECT id FROM xvv_meas) OR channel_id IN (SELECT id FROM xvv_channel) OR sensor_id IN (SELECT id FROM xvv_sensor);
      INSERT INTO xvv_source SELECT signal_source_id FROM core.signal_source WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_identity SELECT source_identity_id FROM core.source_identity WHERE project_id IN (SELECT id FROM xvv_project);
      INSERT INTO xvv_batch SELECT DISTINCT batch_id FROM ingest.sample_ledger WHERE measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_batch SELECT batch_id FROM ingest.batch_journal WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_account SELECT a.account_id FROM auth.account a WHERE a.customer_id IN (SELECT id FROM xvv_customer) ON CONFLICT DO NOTHING;

      -- ---------------------------------------------------------------- 3. sao lưu + xóa (con → cha)
      FOR r IN SELECT * FROM (VALUES
        (1,  'ana.anomaly_review',        'case_id IN (SELECT id FROM xvv_case)'),
        (2,  'ana.anomaly_case',          'case_id IN (SELECT id FROM xvv_case)'),
        (3,  'ana.analysis_run',          'run_id IN (SELECT id FROM xvv_run)'),
        (4,  'alm.read_receipt',          'episode_id IN (SELECT id FROM xvv_episode) OR account_id IN (SELECT id FROM xvv_account)'),
        (5,  'alm.notification',          'episode_id IN (SELECT id FROM xvv_episode) OR project_id IN (SELECT id FROM xvv_project)'),
        (6,  'alm.transition',            'episode_id IN (SELECT id FROM xvv_episode) OR rule_id IN (SELECT id FROM xvv_rule)'),
        (7,  'alm.episode',               'episode_id IN (SELECT id FROM xvv_episode)'),
        (8,  'alm.evaluation',            'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project) OR rule_id IN (SELECT id FROM xvv_rule)'),
        (9,  'alm.measurement_state',     'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project)'),
        (10, 'alm.threshold_rule',        'rule_id IN (SELECT id FROM xvv_rule)'),
        (11, 'eng.calculation_run',       'formula_id IN (SELECT id FROM xvv_formula) OR project_id IN (SELECT id FROM xvv_project)'),
        (12, 'eng.formula_watermark',     'formula_id IN (SELECT id FROM xvv_formula)'),
        (13, 'eng.formula_version',       'formula_id IN (SELECT id FROM xvv_formula)'),
        (14, 'eng.baseline_version',      'measurement_id IN (SELECT id FROM xvv_meas)'),
        (15, 'eng.calibration_version',   'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (16, 'eng.zero_reading',          'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (17, 'geo.depth_position',        'point_id IN (SELECT id FROM xvv_point) OR sensor_id IN (SELECT id FROM xvv_sensor) OR project_id IN (SELECT id FROM xvv_project)'),
        (18, 'geo.geometry_version',      'object_id IN (SELECT id FROM xvv_point) OR object_id IN (SELECT id FROM xvv_station) OR project_id IN (SELECT id FROM xvv_project)'),
        (19, 'geo.import_batch',          'project_id IN (SELECT id FROM xvv_project)'),
        (20, 'mnt.evidence',              'work_order_id IN (SELECT id FROM xvv_wo) OR project_id IN (SELECT id FROM xvv_project)'),
        (21, 'mnt.work_order',            'work_order_id IN (SELECT id FROM xvv_wo)'),
        (22, 'mnt.plan',                  'plan_id IN (SELECT id FROM xvv_plan)'),
        (23, 'ingest.sample_conflict',    'measurement_id IN (SELECT id FROM xvv_meas)'),
        (24, 'ingest.sample_ledger',      'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project)'),
        (25, 'ingest.outbox',             'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (26, 'ingest.sample_conflict',    'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (27, 'ingest.batch_journal',      'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (28, 'ingest.raw_artifact',       'project_id IN (SELECT id FROM xvv_project)'),
        (29, 'ingest.unregistered_device','project_id IN (SELECT id FROM xvv_project)'),
        (30, 'core.source_mapping_version','measurement_id IN (SELECT id FROM xvv_meas) OR channel_id IN (SELECT id FROM xvv_channel) OR sensor_id IN (SELECT id FROM xvv_sensor)'),
        (31, 'core.signal_source',        'signal_source_id IN (SELECT id FROM xvv_source) AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.signal_source_id = t.signal_source_id)'),
        (32, 'core.installation_version', 'point_id IN (SELECT id FROM xvv_point) OR sensor_id IN (SELECT id FROM xvv_sensor)'),
        (33, 'core.measurement_element',  'element_id IN (SELECT id FROM xvv_element)'),
        (34, 'core.physical_sensor',      'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (35, 'core.measurement',          'measurement_id IN (SELECT id FROM xvv_meas)'),
        (36, 'core.monitoring_point',     'point_id IN (SELECT id FROM xvv_point)'),
        (37, 'ops.collector_health',      'project_id IN (SELECT id FROM xvv_project)'),
        (38, 'ops.edge_diagnostic',       'project_id IN (SELECT id FROM xvv_project)'),
        (39, 'core.collector',            'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (40, 'core.source_identity',      'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (41, 'core.station_device_assignment', 'device_id IN (SELECT id FROM xvv_logger) OR station_id IN (SELECT id FROM xvv_station)'),
        (42, 'core.physical_channel',     'channel_id IN (SELECT id FROM xvv_channel)'),
        (43, 'core.datalogger',           'datalogger_id IN (SELECT id FROM xvv_logger)'),
        (44, 'core.station',              'station_id IN (SELECT id FROM xvv_station)'),
        (45, 'auth.project_grant',        'account_id IN (SELECT id FROM xvv_account) OR project_id IN (SELECT id FROM xvv_project)'),
        (46, 'auth.account',              'account_id IN (SELECT id FROM xvv_account)'),
        (47, 'core.project',              'project_id IN (SELECT id FROM xvv_project)'),
        (48, 'core.customer',             'customer_id IN (SELECT id FROM xvv_customer)')
      ) AS x(n, bang, dk) ORDER BY n
      LOOP
        EXECUTE format('SELECT coalesce(jsonb_agg(to_jsonb(t)), ''[]''::jsonb) FROM %s t WHERE %s', r.bang, r.dk) INTO v_rows;
        IF jsonb_array_length(v_rows) > 0 THEN
          EXECUTE format('DELETE FROM %s t WHERE %s', r.bang, r.dk);
          v_backup := jsonb_set(v_backup, ARRAY[r.bang], coalesce(v_backup -> r.bang, '[]'::jsonb) || v_rows);
        END IF;
      END LOOP;

      RETURN jsonb_build_object('kind', p_kind, 'id', p_id, 'at', now(), 'tables', v_backup,
        'measurements', (SELECT coalesce(jsonb_agg(id), '[]'::jsonb) FROM xvv_meas),
        'projects', (SELECT coalesce(jsonb_agg(id), '[]'::jsonb) FROM xvv_project));
    END $fn$;

    REVOKE ALL ON FUNCTION ops.xoa_vinh_vien(text, uuid) FROM PUBLIC;
    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT EXECUTE ON FUNCTION ops.xoa_vinh_vien(text, uuid) TO aito_app;
        GRANT SELECT, INSERT, UPDATE ON ops.trash_item TO aito_app;
        GRANT DELETE ON core.physical_channel TO aito_app; -- bớt kênh CHƯA từng dùng khi sửa datalogger
      END IF;
    END $$;

    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124100348_TRASH_002') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261124100348_TRASH_002', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124110909_GATEWAY_001') THEN
    ALTER TABLE ops.trash_item DROP CONSTRAINT ck_trash_kind;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124110909_GATEWAY_001') THEN
    ALTER TABLE core.datalogger DROP CONSTRAINT ck_datalogger_transport;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124110909_GATEWAY_001') THEN
    CREATE TABLE core.gateway (
        gateway_id uuid NOT NULL,
        project_id uuid NOT NULL,
        code text NOT NULL,
        name text NOT NULL,
        model text NOT NULL,
        station_code text NOT NULL,
        source_identity_id uuid NOT NULL,
        config jsonb NOT NULL,
        config_version integer NOT NULL,
        status text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        created_by text NOT NULL,
        last_seen_at timestamp with time zone,
        last_network text,
        last_transport text,
        deleted_at timestamp with time zone,
        CONSTRAINT pk_gateway PRIMARY KEY (gateway_id),
        CONSTRAINT ck_gateway_status CHECK (status IN ('active','disabled')),
        CONSTRAINT fk_gateway_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT,
        CONSTRAINT fk_gateway_source_identity_source_identity_id FOREIGN KEY (source_identity_id) REFERENCES core.source_identity (source_identity_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124110909_GATEWAY_001') THEN
    CREATE TABLE ops.gateway_sequence (
        gateway_id uuid NOT NULL,
        boot_id text NOT NULL,
        last_sequence bigint NOT NULL,
        last_message_at timestamp with time zone NOT NULL,
        updated_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_gateway_sequence PRIMARY KEY (gateway_id, boot_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124110909_GATEWAY_001') THEN
    ALTER TABLE ops.trash_item ADD CONSTRAINT ck_trash_kind CHECK (kind IN ('CUSTOMER','PROJECT','ACCOUNT','DATALOGGER','SENSOR','CHANNEL','GATEWAY','WORK_ORDER','MAINTENANCE_PLAN','ANALYSIS_RUN'));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124110909_GATEWAY_001') THEN
    ALTER TABLE core.datalogger ADD CONSTRAINT ck_datalogger_transport CHECK (transport IS NULL OR transport IN ('RS485','MODBUS_TCP','TCP_PUSH','SFTP_FILE','HTTP_PUSH','MQTT','WECON'));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124110909_GATEWAY_001') THEN
    CREATE UNIQUE INDEX ix_gateway_project_id_code ON core.gateway (project_id, code) WHERE deleted_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124110909_GATEWAY_001') THEN
    CREATE INDEX ix_gateway_source_identity_id ON core.gateway (source_identity_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124110909_GATEWAY_001') THEN

    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT SELECT, INSERT, UPDATE, DELETE ON core.gateway TO aito_app;
        GRANT SELECT, INSERT, UPDATE, DELETE ON ops.gateway_sequence TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261124110909_GATEWAY_001') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261124110909_GATEWAY_001', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125002311_MAY_001_MayThuThapTuDangKy') THEN
    CREATE TABLE ops.edge_machine (
        machine_id uuid NOT NULL,
        secret_hash text NOT NULL,
        hostname text NOT NULL,
        collector_version text,
        first_seen_at timestamp with time zone NOT NULL,
        last_seen_at timestamp with time zone NOT NULL,
        snapshot jsonb,
        source_identity_id uuid,
        CONSTRAINT pk_edge_machine PRIMARY KEY (machine_id),
        CONSTRAINT fk_edge_machine_source_identity_source_identity_id FOREIGN KEY (source_identity_id) REFERENCES core.source_identity (source_identity_id) ON DELETE SET NULL
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125002311_MAY_001_MayThuThapTuDangKy') THEN
    CREATE UNIQUE INDEX ix_edge_machine_secret_hash ON ops.edge_machine (secret_hash);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125002311_MAY_001_MayThuThapTuDangKy') THEN
    CREATE INDEX ix_edge_machine_source_identity_id ON ops.edge_machine (source_identity_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125002311_MAY_001_MayThuThapTuDangKy') THEN

    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT SELECT, INSERT, UPDATE ON ops.edge_machine TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125002311_MAY_001_MayThuThapTuDangKy') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261125002311_MAY_001_MayThuThapTuDangKy', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125022755_TRUYEN_001_TruyenDuLieuCoQuan') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'xfer') THEN
            CREATE SCHEMA xfer;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125022755_TRUYEN_001_TruyenDuLieuCoQuan') THEN
    CREATE TABLE xfer.destination (
        destination_id uuid NOT NULL,
        project_id uuid NOT NULL,
        name text NOT NULL,
        agency text NOT NULL,
        protocol text NOT NULL,
        format text NOT NULL,
        province_code text NOT NULL,
        facility_code text NOT NULL,
        host text,
        port integer,
        remote_path text,
        url text,
        auth_mode text,
        username text,
        secret_enc bytea,
        email_to text,
        separator text NOT NULL,
        interval_minutes integer NOT NULL,
        enabled boolean NOT NULL,
        sent_until timestamp with time zone NOT NULL,
        last_run_at timestamp with time zone,
        last_success_at timestamp with time zone,
        last_error text,
        created_at timestamp with time zone NOT NULL,
        created_by text NOT NULL,
        deleted_at timestamp with time zone,
        CONSTRAINT pk_destination PRIMARY KEY (destination_id),
        CONSTRAINT ck_destination_format CHECK (format IN ('TT17_FTP_01','TT17_FTP_02','TT17_FTP_03','TT17_JSON','CSV')),
        CONSTRAINT ck_destination_interval CHECK (interval_minutes BETWEEN 1 AND 1440),
        CONSTRAINT ck_destination_protocol CHECK (protocol IN ('FTP','FTPS','SFTP','HTTPS','EMAIL')),
        CONSTRAINT fk_destination_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125022755_TRUYEN_001_TruyenDuLieuCoQuan') THEN
    CREATE TABLE xfer.item (
        item_id uuid NOT NULL,
        destination_id uuid NOT NULL,
        measurement_id uuid NOT NULL,
        station_code text NOT NULL,
        parameter_code text NOT NULL,
        unit text NOT NULL,
        sort_order integer NOT NULL,
        CONSTRAINT pk_item PRIMARY KEY (item_id),
        CONSTRAINT fk_item_destination_destination_id FOREIGN KEY (destination_id) REFERENCES xfer.destination (destination_id) ON DELETE CASCADE,
        CONSTRAINT fk_item_measurements_measurement_id FOREIGN KEY (measurement_id) REFERENCES core.measurement (measurement_id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125022755_TRUYEN_001_TruyenDuLieuCoQuan') THEN
    CREATE TABLE xfer.log (
        log_id uuid NOT NULL,
        destination_id uuid NOT NULL,
        project_id uuid NOT NULL,
        kind text NOT NULL,
        started_at timestamp with time zone NOT NULL,
        finished_at timestamp with time zone,
        period_from timestamp with time zone,
        period_to timestamp with time zone,
        records integer NOT NULL,
        status text NOT NULL,
        files text,
        error text,
        actor text,
        CONSTRAINT pk_log PRIMARY KEY (log_id),
        CONSTRAINT fk_log_destination_destination_id FOREIGN KEY (destination_id) REFERENCES xfer.destination (destination_id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125022755_TRUYEN_001_TruyenDuLieuCoQuan') THEN
    CREATE INDEX ix_destination_project_id ON xfer.destination (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125022755_TRUYEN_001_TruyenDuLieuCoQuan') THEN
    CREATE UNIQUE INDEX ix_item_destination_id_measurement_id ON xfer.item (destination_id, measurement_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125022755_TRUYEN_001_TruyenDuLieuCoQuan') THEN
    CREATE INDEX ix_item_measurement_id ON xfer.item (measurement_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125022755_TRUYEN_001_TruyenDuLieuCoQuan') THEN
    CREATE INDEX ix_log_destination_id_started_at ON xfer.log (destination_id, started_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125022755_TRUYEN_001_TruyenDuLieuCoQuan') THEN

    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT USAGE ON SCHEMA xfer TO aito_app;
        GRANT SELECT, INSERT, UPDATE ON xfer.destination, xfer.log TO aito_app;
        GRANT SELECT, INSERT, UPDATE, DELETE ON xfer.item TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125022755_TRUYEN_001_TruyenDuLieuCoQuan') THEN
    -- Xóa vĩnh viễn (QĐ chủ dự án 24/11/2026, 2a): xóa HẲN một đối tượng cùng mọi thứ thuộc về nó, kể cả số liệu đo trong PostgreSQL.
    -- Trả về bản sao lưu (jsonb: mọi dòng đã xóa theo bảng) + danh sách phép đo để lớp ứng dụng xóa tiếp trong ClickHouse.
    -- Ứng dụng GHI TỆP SAO LƯU rồi mới cam kết giao dịch → không bao giờ xóa mà chưa sao lưu được.
    -- SECURITY DEFINER + session_replication_role=replica: vượt các trigger "bất biến" của sổ mẫu/nhật ký lô CHỈ trong hàm này;
    -- thứ tự xóa con → cha nên không để lại dòng mồ côi. Nhật ký kiểm toán (ops.audit_event) KHÔNG xóa.
    CREATE OR REPLACE FUNCTION ops.xoa_vinh_vien(p_kind text, p_id uuid) RETURNS jsonb
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
    DECLARE
      v_backup jsonb := '{}'::jsonb;
      v_rows jsonb;
      r record;
    BEGIN
      IF p_kind NOT IN ('CUSTOMER','PROJECT','ACCOUNT','DATALOGGER','SENSOR','CHANNEL','WORK_ORDER','MAINTENANCE_PLAN','ANALYSIS_RUN') THEN
        RAISE EXCEPTION 'Loại không hợp lệ: %', p_kind USING ERRCODE = 'check_violation';
      END IF;
      SET LOCAL session_replication_role = replica;

      DROP TABLE IF EXISTS xvv_customer, xvv_project, xvv_account, xvv_logger, xvv_channel, xvv_station, xvv_point, xvv_meas, xvv_sensor,
        xvv_element, xvv_formula, xvv_rule, xvv_episode, xvv_run, xvv_case, xvv_wo, xvv_plan, xvv_source, xvv_batch, xvv_identity;
      CREATE TEMP TABLE xvv_customer(id uuid PRIMARY KEY) ON COMMIT DROP;  CREATE TEMP TABLE xvv_project(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_account(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_logger(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_channel(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_station(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_point(id uuid PRIMARY KEY) ON COMMIT DROP;     CREATE TEMP TABLE xvv_meas(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_sensor(id uuid PRIMARY KEY) ON COMMIT DROP;    CREATE TEMP TABLE xvv_element(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_formula(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_rule(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_episode(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_run(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_case(id uuid PRIMARY KEY) ON COMMIT DROP;      CREATE TEMP TABLE xvv_wo(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_plan(id uuid PRIMARY KEY) ON COMMIT DROP;      CREATE TEMP TABLE xvv_source(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_batch(id uuid PRIMARY KEY) ON COMMIT DROP;     CREATE TEMP TABLE xvv_identity(id uuid PRIMARY KEY) ON COMMIT DROP;

      -- ---------------------------------------------------------------- 1. tập đối tượng theo loại
      IF p_kind = 'CUSTOMER' THEN
        INSERT INTO xvv_customer VALUES (p_id);
        INSERT INTO xvv_project SELECT project_id FROM core.project WHERE customer_id = p_id;
        INSERT INTO xvv_account SELECT account_id FROM auth.account WHERE customer_id = p_id;
      ELSIF p_kind = 'PROJECT' THEN
        INSERT INTO xvv_project VALUES (p_id);
      ELSIF p_kind = 'ACCOUNT' THEN
        INSERT INTO xvv_account VALUES (p_id);
      ELSIF p_kind = 'SENSOR' THEN
        INSERT INTO xvv_point VALUES (p_id);
      ELSIF p_kind = 'DATALOGGER' THEN
        INSERT INTO xvv_logger VALUES (p_id);
        INSERT INTO xvv_channel SELECT channel_id FROM core.physical_channel WHERE datalogger_id = p_id;
        -- chuỗi thô chỉ từng nối vào kênh của datalogger này và không thuộc cảm biến nào (khai báo cũ / số đọc chưa lắp cảm biến)
        INSERT INTO xvv_meas SELECT DISTINCT m.measurement_id FROM core.source_mapping_version mv JOIN core.measurement m ON m.measurement_id = mv.measurement_id
          WHERE mv.channel_id IN (SELECT id FROM xvv_channel) AND m.point_id IS NULL
            AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.measurement_id = m.measurement_id AND o.channel_id NOT IN (SELECT id FROM xvv_channel))
          ON CONFLICT DO NOTHING;
      ELSIF p_kind = 'CHANNEL' THEN
        -- số đọc thô (không thuộc cảm biến) đã bị xóa khỏi kênh này và không từng nối kênh khác
        INSERT INTO xvv_meas SELECT DISTINCT m.measurement_id FROM core.source_mapping_version mv JOIN core.measurement m ON m.measurement_id = mv.measurement_id
          WHERE mv.channel_id = p_id AND m.point_id IS NULL AND m.deleted_at IS NOT NULL
            AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.measurement_id = m.measurement_id AND o.channel_id IS DISTINCT FROM p_id);
      ELSIF p_kind = 'WORK_ORDER' THEN
        INSERT INTO xvv_wo VALUES (p_id);
      ELSIF p_kind = 'MAINTENANCE_PLAN' THEN
        INSERT INTO xvv_plan VALUES (p_id);
        INSERT INTO xvv_wo SELECT work_order_id FROM mnt.work_order WHERE plan_id = p_id;
      ELSIF p_kind = 'ANALYSIS_RUN' THEN
        INSERT INTO xvv_run VALUES (p_id);
      END IF;

      -- ---------------------------------------------------------------- 2. bao đóng theo quan hệ
      INSERT INTO xvv_point SELECT point_id FROM core.monitoring_point WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_meas SELECT measurement_id FROM core.measurement WHERE project_id IN (SELECT id FROM xvv_project) OR point_id IN (SELECT id FROM xvv_point) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_station SELECT station_id FROM core.station WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_logger SELECT a.device_id FROM core.station_device_assignment a WHERE a.device_kind = 'DATALOGGER' AND a.station_id IN (SELECT id FROM xvv_station)
        AND NOT EXISTS (SELECT 1 FROM core.station_device_assignment o JOIN core.station s ON s.station_id = o.station_id
                        WHERE o.device_id = a.device_id AND s.project_id NOT IN (SELECT id FROM xvv_project)) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_channel SELECT channel_id FROM core.physical_channel WHERE datalogger_id IN (SELECT id FROM xvv_logger) ON CONFLICT DO NOTHING;
      -- serial cảm biến chỉ từng lắp tại các vị trí bị xóa
      INSERT INTO xvv_sensor SELECT DISTINCT i.sensor_id FROM core.installation_version i WHERE i.point_id IN (SELECT id FROM xvv_point)
        AND NOT EXISTS (SELECT 1 FROM core.installation_version o WHERE o.sensor_id = i.sensor_id AND o.point_id NOT IN (SELECT id FROM xvv_point)) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_element SELECT element_id FROM core.measurement_element WHERE sensor_id IN (SELECT id FROM xvv_sensor);
      INSERT INTO xvv_formula SELECT formula_id FROM eng.formula_version WHERE project_id IN (SELECT id FROM xvv_project) OR sensor_id IN (SELECT id FROM xvv_sensor)
        OR output_measurement_id IN (SELECT id FROM xvv_meas) OR frequency_measurement_id IN (SELECT id FROM xvv_meas) OR temperature_measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_rule SELECT rule_id FROM alm.threshold_rule WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_episode SELECT episode_id FROM alm.episode WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_run SELECT run_id FROM ana.analysis_run WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_case SELECT case_id FROM ana.anomaly_case WHERE run_id IN (SELECT id FROM xvv_run) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_plan SELECT plan_id FROM mnt.plan WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_wo SELECT work_order_id FROM mnt.work_order WHERE project_id IN (SELECT id FROM xvv_project) OR point_id IN (SELECT id FROM xvv_point)
        OR plan_id IN (SELECT id FROM xvv_plan) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_source SELECT DISTINCT signal_source_id FROM core.source_mapping_version
        WHERE measurement_id IN (SELECT id FROM xvv_meas) OR channel_id IN (SELECT id FROM xvv_channel) OR sensor_id IN (SELECT id FROM xvv_sensor);
      INSERT INTO xvv_source SELECT signal_source_id FROM core.signal_source WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_identity SELECT source_identity_id FROM core.source_identity WHERE project_id IN (SELECT id FROM xvv_project);
      INSERT INTO xvv_batch SELECT DISTINCT batch_id FROM ingest.sample_ledger WHERE measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_batch SELECT batch_id FROM ingest.batch_journal WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_account SELECT a.account_id FROM auth.account a WHERE a.customer_id IN (SELECT id FROM xvv_customer) ON CONFLICT DO NOTHING;

      -- ---------------------------------------------------------------- 3. sao lưu + xóa (con → cha)
      FOR r IN SELECT * FROM (VALUES
        -- 25/11: truyền dữ liệu về cơ quan (xfer), gateway WECON, máy thu thập tự đăng ký của dự án bị xóa (máy tự đăng ký lại ở trạng thái chưa gán)
        (-7, 'xfer.log',                  'project_id IN (SELECT id FROM xvv_project) OR destination_id IN (SELECT destination_id FROM xfer.destination WHERE project_id IN (SELECT id FROM xvv_project))'),
        (-6, 'xfer.item',                 'measurement_id IN (SELECT id FROM xvv_meas) OR destination_id IN (SELECT destination_id FROM xfer.destination WHERE project_id IN (SELECT id FROM xvv_project))'),
        (-5, 'xfer.destination',          'project_id IN (SELECT id FROM xvv_project)'),
        (-4, 'ops.gateway_sequence',      'gateway_id IN (SELECT gateway_id FROM core.gateway WHERE project_id IN (SELECT id FROM xvv_project))'),
        (-3, 'core.gateway',              'project_id IN (SELECT id FROM xvv_project)'),
        (-2, 'ops.edge_machine',          'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (1,  'ana.anomaly_review',        'case_id IN (SELECT id FROM xvv_case)'),
        (2,  'ana.anomaly_case',          'case_id IN (SELECT id FROM xvv_case)'),
        (3,  'ana.analysis_run',          'run_id IN (SELECT id FROM xvv_run)'),
        (4,  'alm.read_receipt',          'episode_id IN (SELECT id FROM xvv_episode) OR account_id IN (SELECT id FROM xvv_account)'),
        (5,  'alm.notification',          'episode_id IN (SELECT id FROM xvv_episode) OR project_id IN (SELECT id FROM xvv_project)'),
        (6,  'alm.transition',            'episode_id IN (SELECT id FROM xvv_episode) OR rule_id IN (SELECT id FROM xvv_rule)'),
        (7,  'alm.episode',               'episode_id IN (SELECT id FROM xvv_episode)'),
        (8,  'alm.evaluation',            'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project) OR rule_id IN (SELECT id FROM xvv_rule)'),
        (9,  'alm.measurement_state',     'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project)'),
        (10, 'alm.threshold_rule',        'rule_id IN (SELECT id FROM xvv_rule)'),
        (11, 'eng.calculation_run',       'formula_id IN (SELECT id FROM xvv_formula) OR project_id IN (SELECT id FROM xvv_project)'),
        (12, 'eng.formula_watermark',     'formula_id IN (SELECT id FROM xvv_formula)'),
        (13, 'eng.formula_version',       'formula_id IN (SELECT id FROM xvv_formula)'),
        (14, 'eng.baseline_version',      'measurement_id IN (SELECT id FROM xvv_meas)'),
        (15, 'eng.calibration_version',   'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (16, 'eng.zero_reading',          'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (17, 'geo.depth_position',        'point_id IN (SELECT id FROM xvv_point) OR sensor_id IN (SELECT id FROM xvv_sensor) OR project_id IN (SELECT id FROM xvv_project)'),
        (18, 'geo.geometry_version',      'object_id IN (SELECT id FROM xvv_point) OR object_id IN (SELECT id FROM xvv_station) OR project_id IN (SELECT id FROM xvv_project)'),
        (19, 'geo.import_batch',          'project_id IN (SELECT id FROM xvv_project)'),
        (20, 'mnt.evidence',              'work_order_id IN (SELECT id FROM xvv_wo) OR project_id IN (SELECT id FROM xvv_project)'),
        (21, 'mnt.work_order',            'work_order_id IN (SELECT id FROM xvv_wo)'),
        (22, 'mnt.plan',                  'plan_id IN (SELECT id FROM xvv_plan)'),
        (23, 'ingest.sample_conflict',    'measurement_id IN (SELECT id FROM xvv_meas)'),
        (24, 'ingest.sample_ledger',      'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project)'),
        (25, 'ingest.outbox',             'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (26, 'ingest.sample_conflict',    'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (27, 'ingest.batch_journal',      'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (28, 'ingest.raw_artifact',       'project_id IN (SELECT id FROM xvv_project)'),
        (29, 'ingest.unregistered_device','project_id IN (SELECT id FROM xvv_project)'),
        (30, 'core.source_mapping_version','measurement_id IN (SELECT id FROM xvv_meas) OR channel_id IN (SELECT id FROM xvv_channel) OR sensor_id IN (SELECT id FROM xvv_sensor)'),
        (31, 'core.signal_source',        'signal_source_id IN (SELECT id FROM xvv_source) AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.signal_source_id = t.signal_source_id)'),
        (32, 'core.installation_version', 'point_id IN (SELECT id FROM xvv_point) OR sensor_id IN (SELECT id FROM xvv_sensor)'),
        (33, 'core.measurement_element',  'element_id IN (SELECT id FROM xvv_element)'),
        (34, 'core.physical_sensor',      'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (35, 'core.measurement',          'measurement_id IN (SELECT id FROM xvv_meas)'),
        (36, 'core.monitoring_point',     'point_id IN (SELECT id FROM xvv_point)'),
        (37, 'ops.collector_health',      'project_id IN (SELECT id FROM xvv_project)'),
        (38, 'ops.edge_diagnostic',       'project_id IN (SELECT id FROM xvv_project)'),
        (39, 'core.collector',            'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (40, 'core.source_identity',      'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (41, 'core.station_device_assignment', 'device_id IN (SELECT id FROM xvv_logger) OR station_id IN (SELECT id FROM xvv_station)'),
        (42, 'core.physical_channel',     'channel_id IN (SELECT id FROM xvv_channel)'),
        (43, 'core.datalogger',           'datalogger_id IN (SELECT id FROM xvv_logger)'),
        (44, 'core.station',              'station_id IN (SELECT id FROM xvv_station)'),
        (45, 'auth.project_grant',        'account_id IN (SELECT id FROM xvv_account) OR project_id IN (SELECT id FROM xvv_project)'),
        (46, 'auth.account',              'account_id IN (SELECT id FROM xvv_account)'),
        (47, 'core.project',              'project_id IN (SELECT id FROM xvv_project)'),
        (48, 'core.customer',             'customer_id IN (SELECT id FROM xvv_customer)')
      ) AS x(n, bang, dk) ORDER BY n
      LOOP
        EXECUTE format('SELECT coalesce(jsonb_agg(to_jsonb(t)), ''[]''::jsonb) FROM %s t WHERE %s', r.bang, r.dk) INTO v_rows;
        IF jsonb_array_length(v_rows) > 0 THEN
          EXECUTE format('DELETE FROM %s t WHERE %s', r.bang, r.dk);
          v_backup := jsonb_set(v_backup, ARRAY[r.bang], coalesce(v_backup -> r.bang, '[]'::jsonb) || v_rows);
        END IF;
      END LOOP;

      RETURN jsonb_build_object('kind', p_kind, 'id', p_id, 'at', now(), 'tables', v_backup,
        'measurements', (SELECT coalesce(jsonb_agg(id), '[]'::jsonb) FROM xvv_meas),
        'projects', (SELECT coalesce(jsonb_agg(id), '[]'::jsonb) FROM xvv_project));
    END $fn$;

    REVOKE ALL ON FUNCTION ops.xoa_vinh_vien(text, uuid) FROM PUBLIC;
    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT EXECUTE ON FUNCTION ops.xoa_vinh_vien(text, uuid) TO aito_app;
        GRANT SELECT, INSERT, UPDATE ON ops.trash_item TO aito_app;
        GRANT DELETE ON core.physical_channel TO aito_app; -- bớt kênh CHƯA từng dùng khi sửa datalogger
        GRANT DELETE ON xfer.item TO aito_app; -- bỏ cảm biến khỏi danh sách gửi
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125022755_TRUYEN_001_TruyenDuLieuCoQuan') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261125022755_TRUYEN_001_TruyenDuLieuCoQuan', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125094358_ACE_001_HoSoThietBiAce') THEN
    INSERT INTO core.device_profile (code, approval_status, clock_policy, interface_type, manufacturer, min_cycle_seconds, model_code, notes, source_doc, spec_version)
    VALUES ('ACE_ADL200A_R01', 'APPROVED', 'SOURCE_CLOCK', 'ASCII_SERIAL', 'ACE Instrument', 300, 'ADL-200A', 'Lệnh ASCII >>?1,ID,MEA; qua gateway WECON (phương án B, 25/11). Giờ = giờ mốc gateway đã hiệu chỉnh theo máy chủ. Chỉ lệnh đo – không lệnh ghi.', 'ADL-200A Specifications, Commands / Protocol (EN); Smart Logger ADL-200A manual – Documents/rfcode/ACE', 'R01');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125094358_ACE_001_HoSoThietBiAce') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261125094358_ACE_001_HoSoThietBiAce', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125114810_UNIT_001_KgCm2') THEN
    INSERT INTO core.unit (code, dimension, name_en, name_vi, to_si_factor, to_si_offset)
    VALUES ('kg/cm²', 'pressure', 'kilogram-force per square centimetre', 'kilôgam lực/xentimét vuông', 98066.5, 0.0);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261125114810_UNIT_001_KgCm2') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261125114810_UNIT_001_KgCm2', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261126071833_PROJECT_001_ThietLapDuAn') THEN
    ALTER TABLE core.project ADD address text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261126071833_PROJECT_001_ThietLapDuAn') THEN
    ALTER TABLE core.project ADD description text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261126071833_PROJECT_001_ThietLapDuAn') THEN
    ALTER TABLE core.project ADD latitude double precision;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261126071833_PROJECT_001_ThietLapDuAn') THEN
    ALTER TABLE core.project ADD longitude double precision;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261126071833_PROJECT_001_ThietLapDuAn') THEN
    ALTER TABLE core.project ADD measure_interval_seconds integer;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261126071833_PROJECT_001_ThietLapDuAn') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261126071833_PROJECT_001_ThietLapDuAn', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261127122031_TOOLS_001_CongCuCongKhai') THEN
    CREATE TABLE ops.tool_lead (
        lead_id uuid NOT NULL,
        email text NOT NULL,
        name text,
        organization text,
        phone text,
        first_tool text NOT NULL,
        key_hash text NOT NULL,
        consent boolean NOT NULL,
        created_at timestamp with time zone NOT NULL,
        last_seen_at timestamp with time zone NOT NULL,
        uses integer NOT NULL,
        CONSTRAINT pk_tool_lead PRIMARY KEY (lead_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261127122031_TOOLS_001_CongCuCongKhai') THEN
    CREATE TABLE ops.tool_usage (
        day date NOT NULL,
        tool text NOT NULL,
        tier text NOT NULL,
        count integer NOT NULL,
        CONSTRAINT pk_tool_usage PRIMARY KEY (day, tool, tier)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261127122031_TOOLS_001_CongCuCongKhai') THEN
    CREATE UNIQUE INDEX ix_tool_lead_email ON ops.tool_lead (email);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261127122031_TOOLS_001_CongCuCongKhai') THEN
    CREATE UNIQUE INDEX ix_tool_lead_key_hash ON ops.tool_lead (key_hash);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261127122031_TOOLS_001_CongCuCongKhai') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261127122031_TOOLS_001_CongCuCongKhai', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128002854_EDGE_002_MotMayNhieuDuAn') THEN
    CREATE TABLE ops.edge_machine_identity (
        machine_id uuid NOT NULL,
        source_identity_id uuid NOT NULL,
        linked_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_edge_machine_identity PRIMARY KEY (machine_id, source_identity_id),
        CONSTRAINT fk_edge_machine_identity_edge_machine_machine_id FOREIGN KEY (machine_id) REFERENCES ops.edge_machine (machine_id) ON DELETE CASCADE,
        CONSTRAINT fk_edge_machine_identity_source_identity_source_identity_id FOREIGN KEY (source_identity_id) REFERENCES core.source_identity (source_identity_id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128002854_EDGE_002_MotMayNhieuDuAn') THEN
    CREATE UNIQUE INDEX ix_edge_machine_identity_source_identity_id ON ops.edge_machine_identity (source_identity_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128002854_EDGE_002_MotMayNhieuDuAn') THEN

    INSERT INTO ops.edge_machine_identity (machine_id, source_identity_id, linked_at)
    SELECT m.machine_id, m.source_identity_id, m.first_seen_at FROM ops.edge_machine m
    WHERE m.source_identity_id IS NOT NULL
    ON CONFLICT DO NOTHING;
    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT SELECT, INSERT, UPDATE, DELETE ON ops.edge_machine_identity TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128002854_EDGE_002_MotMayNhieuDuAn') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261128002854_EDGE_002_MotMayNhieuDuAn', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'fc') THEN
            CREATE SCHEMA fc;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE TABLE fc.job (
        job_id uuid NOT NULL,
        project_id uuid NOT NULL,
        kind text NOT NULL,
        payload jsonb NOT NULL,
        status text NOT NULL,
        progress double precision NOT NULL,
        cancel_requested boolean NOT NULL,
        leased_until timestamp with time zone,
        error text,
        result_id uuid,
        created_by text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        started_at timestamp with time zone,
        finished_at timestamp with time zone,
        CONSTRAINT pk_job PRIMARY KEY (job_id),
        CONSTRAINT ck_job_status CHECK (status IN ('QUEUED','RUNNING','DONE','FAILED','CANCELLED'))
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE TABLE fc.load_event (
        event_id uuid NOT NULL,
        deleted_at timestamp with time zone,
        project_id uuid NOT NULL,
        structure_id uuid,
        kind text NOT NULL,
        point_ids uuid[] NOT NULL,
        start_at timestamp with time zone NOT NULL,
        end_at timestamp with time zone,
        value double precision,
        unit text,
        note text,
        recorded_at timestamp with time zone NOT NULL,
        superseded_at timestamp with time zone,
        superseded_by uuid,
        created_by text NOT NULL,
        change_reason text NOT NULL,
        CONSTRAINT pk_load_event PRIMARY KEY (event_id),
        CONSTRAINT ck_load_event_interval CHECK (end_at IS NULL OR end_at > start_at),
        CONSTRAINT ck_load_event_kind CHECK (kind IN ('FILL','HOLD','UNLOAD','EXCAVATE','SUPPORT','DEWATER','LOAD')),
        CONSTRAINT fk_load_event_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE TABLE fc.manual_correction (
        correction_id uuid NOT NULL,
        project_id uuid NOT NULL,
        measurement_id uuid NOT NULL,
        measured_at timestamp with time zone NOT NULL,
        old_source_sample_id text NOT NULL,
        new_source_sample_id text NOT NULL,
        reason text NOT NULL,
        created_by text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_manual_correction PRIMARY KEY (correction_id),
        CONSTRAINT fk_manual_correction_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE TABLE fc.manual_source (
        project_id uuid NOT NULL,
        source_identity_id uuid NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_manual_source PRIMARY KEY (project_id),
        CONSTRAINT fk_manual_source_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT,
        CONSTRAINT fk_manual_source_source_identity_source_identity_id FOREIGN KEY (source_identity_id) REFERENCES core.source_identity (source_identity_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE TABLE fc.model_version (
        model_id uuid NOT NULL,
        deleted_at timestamp with time zone,
        project_id uuid NOT NULL,
        problem text NOT NULL,
        algorithm text NOT NULL,
        algorithm_version text NOT NULL,
        measurement_id uuid NOT NULL,
        window_from timestamp with time zone NOT NULL,
        window_to timestamp with time zone NOT NULL,
        load_event_id uuid,
        params jsonb NOT NULL,
        data_cutoff timestamp with time zone NOT NULL,
        input_fingerprint text NOT NULL,
        result jsonb NOT NULL,
        acceptance jsonb,
        valid_status text NOT NULL,
        approval_status text NOT NULL,
        created_by text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        approved_by text,
        approved_at timestamp with time zone,
        decision_note text,
        CONSTRAINT pk_model_version PRIMARY KEY (model_id),
        CONSTRAINT ck_model_approval CHECK (approval_status IN ('DRAFT','APPROVED','REJECTED')),
        CONSTRAINT ck_model_window CHECK (window_to > window_from),
        CONSTRAINT fk_model_version_measurements_measurement_id FOREIGN KEY (measurement_id) REFERENCES core.measurement (measurement_id) ON DELETE RESTRICT,
        CONSTRAINT fk_model_version_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE TABLE fc.scenario (
        scenario_id uuid NOT NULL,
        project_id uuid NOT NULL,
        kind text NOT NULL,
        inputs jsonb NOT NULL,
        created_by text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_scenario PRIMARY KEY (scenario_id),
        CONSTRAINT fk_scenario_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE TABLE fc.series_role (
        role_id uuid NOT NULL,
        deleted_at timestamp with time zone,
        project_id uuid NOT NULL,
        measurement_id uuid NOT NULL,
        structure_id uuid,
        role text NOT NULL,
        sign smallint NOT NULL,
        baseline_id uuid,
        group_code text,
        effective_from timestamp with time zone NOT NULL,
        effective_to timestamp with time zone,
        recorded_at timestamp with time zone NOT NULL,
        superseded_at timestamp with time zone,
        created_by text NOT NULL,
        change_reason text NOT NULL,
        CONSTRAINT pk_series_role PRIMARY KEY (role_id),
        CONSTRAINT ck_series_role CHECK (role IN ('SETTLEMENT','MARK_ELEVATION','EMBANKMENT_HEIGHT','EXCAVATION_DEPTH','LOAD','RESERVOIR_UP','RESERVOIR_DOWN','GROUNDWATER','PORE_PRESSURE','HEAD','AIR_TEMP','CONCRETE_TEMP','RAIN','BAROMETRIC','DISP_X','DISP_Y','DISP_Z','WALL_DISP')),
        CONSTRAINT ck_series_role_interval CHECK (effective_to IS NULL OR effective_to > effective_from),
        CONSTRAINT ck_series_role_sign CHECK (sign IN (-1, 1)),
        CONSTRAINT fk_series_role_baseline_version_baseline_id FOREIGN KEY (baseline_id) REFERENCES eng.baseline_version (baseline_id) ON DELETE RESTRICT,
        CONSTRAINT fk_series_role_measurements_measurement_id FOREIGN KEY (measurement_id) REFERENCES core.measurement (measurement_id) ON DELETE RESTRICT,
        CONSTRAINT fk_series_role_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE TABLE fc.structure_profile (
        version_id uuid NOT NULL,
        deleted_at timestamp with time zone,
        structure_id uuid NOT NULL,
        project_id uuid NOT NULL,
        kind text NOT NULL,
        name text NOT NULL,
        vertical_datum text,
        crs_code text,
        params jsonb NOT NULL,
        revision integer NOT NULL,
        recorded_at timestamp with time zone NOT NULL,
        superseded_at timestamp with time zone,
        created_by text NOT NULL,
        change_reason text NOT NULL,
        CONSTRAINT pk_structure_profile PRIMARY KEY (version_id),
        CONSTRAINT ck_structure_kind CHECK (kind IN ('DAM_GRAVITY','DAM_RCC','DAM_ARCH','DAM_EARTH','DAM_ROCKFILL','DAM_CFRD','EXCAVATION','EMBANKMENT_SOFT_GROUND','BUILDING','INDUSTRIAL','EQUIPMENT_FOUNDATION','TANK','SILO')),
        CONSTRAINT fk_structure_profile_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE TABLE fc.survey_epoch (
        epoch_id uuid NOT NULL,
        deleted_at timestamp with time zone,
        project_id uuid NOT NULL,
        structure_id uuid,
        epoch_at timestamp with time zone NOT NULL,
        method text NOT NULL,
        adjustment_source text NOT NULL,
        software text,
        report_sha256 text,
        batch_id uuid,
        stats jsonb NOT NULL,
        points jsonb NOT NULL,
        note text,
        created_by text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_survey_epoch PRIMARY KEY (epoch_id),
        CONSTRAINT ck_epoch_method CHECK (method IN ('LEVELING','TOTAL_STATION','GNSS','PLUMB','MANUAL')),
        CONSTRAINT ck_epoch_source CHECK (adjustment_source IN ('AITO_LEVELNET','AITO_PLANNET','EXTERNAL','NONE')),
        CONSTRAINT fk_survey_epoch_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE TABLE fc.forecast_run (
        run_id uuid NOT NULL,
        deleted_at timestamp with time zone,
        project_id uuid NOT NULL,
        model_id uuid NOT NULL,
        scenario_id uuid,
        origin_at timestamp with time zone NOT NULL,
        horizon_days double precision NOT NULL,
        status text NOT NULL,
        series jsonb NOT NULL,
        outputs jsonb NOT NULL,
        warnings jsonb NOT NULL,
        u_confirmed_by text,
        u_confirmed_at timestamp with time zone,
        created_by text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_forecast_run PRIMARY KEY (run_id),
        CONSTRAINT fk_forecast_run_model_version_model_id FOREIGN KEY (model_id) REFERENCES fc.model_version (model_id) ON DELETE RESTRICT,
        CONSTRAINT fk_forecast_run_scenario_scenario_id FOREIGN KEY (scenario_id) REFERENCES fc.scenario (scenario_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE INDEX ix_forecast_run_model_id ON fc.forecast_run (model_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE INDEX ix_forecast_run_project_id_created_at ON fc.forecast_run (project_id, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE INDEX ix_forecast_run_scenario_id ON fc.forecast_run (scenario_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE INDEX ix_job_project_id ON fc.job (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE INDEX ix_job_status_created_at ON fc.job (status, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE INDEX ix_load_event_project_id_start_at ON fc.load_event (project_id, start_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE INDEX ix_manual_correction_measurement_id_measured_at ON fc.manual_correction (measurement_id, measured_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE UNIQUE INDEX ix_manual_correction_old_source_sample_id ON fc.manual_correction (old_source_sample_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE INDEX ix_manual_correction_project_id ON fc.manual_correction (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE UNIQUE INDEX ix_manual_source_source_identity_id ON fc.manual_source (source_identity_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE INDEX ix_model_version_measurement_id ON fc.model_version (measurement_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE INDEX ix_model_version_project_id_measurement_id_created_at ON fc.model_version (project_id, measurement_id, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE INDEX ix_scenario_project_id ON fc.scenario (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE INDEX ix_series_role_baseline_id ON fc.series_role (baseline_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE INDEX ix_series_role_measurement_id ON fc.series_role (measurement_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE INDEX ix_series_role_project_id_role ON fc.series_role (project_id, role);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE INDEX ix_structure_profile_project_id ON fc.structure_profile (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE UNIQUE INDEX ix_structure_profile_structure_id ON fc.structure_profile (structure_id) WHERE superseded_at IS NULL AND deleted_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    CREATE INDEX ix_survey_epoch_project_id_epoch_at ON fc.survey_epoch (project_id, epoch_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    -- FC_001 (28/11/2026): ràng buộc, bất biến, quyền cho schema fc – G1-DOT1/03_THIET-KE-NEN.
    -- Vai trò chuỗi: một phép đo không có hai vai trò hiệu lực chồng thời gian.
    ALTER TABLE fc.series_role ADD CONSTRAINT ex_series_role_no_overlap EXCLUDE USING gist (
      measurement_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&
    ) WHERE (superseded_at IS NULL AND deleted_at IS NULL);

    -- Bất biến: phiên bản mô hình chỉ được cập nhật trường duyệt + deleted_at; lần dự báo chỉ được cập nhật xác nhận U + deleted_at; không DELETE.
    CREATE OR REPLACE FUNCTION fc.chan_sua_mo_hinh() RETURNS trigger LANGUAGE plpgsql AS $fn$
    BEGIN
      IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'fc.model_version là bất biến – không xóa (dùng Thùng rác)' USING ERRCODE = 'check_violation'; END IF;
      IF (to_jsonb(NEW) - ARRAY['approval_status','approved_by','approved_at','decision_note','deleted_at'])
         IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['approval_status','approved_by','approved_at','decision_note','deleted_at']) THEN
        RAISE EXCEPTION 'fc.model_version là bất biến – chỉ được ghi quyết định duyệt' USING ERRCODE = 'check_violation';
      END IF;
      RETURN NEW;
    END $fn$;
    CREATE TRIGGER tg_model_version_bat_bien BEFORE UPDATE OR DELETE ON fc.model_version FOR EACH ROW EXECUTE FUNCTION fc.chan_sua_mo_hinh();

    CREATE OR REPLACE FUNCTION fc.chan_sua_du_bao() RETURNS trigger LANGUAGE plpgsql AS $fn$
    BEGIN
      IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'fc.forecast_run là bất biến – không xóa (dùng Thùng rác)' USING ERRCODE = 'check_violation'; END IF;
      IF (to_jsonb(NEW) - ARRAY['u_confirmed_by','u_confirmed_at','deleted_at']) IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['u_confirmed_by','u_confirmed_at','deleted_at']) THEN
        RAISE EXCEPTION 'fc.forecast_run là bất biến' USING ERRCODE = 'check_violation';
      END IF;
      RETURN NEW;
    END $fn$;
    CREATE TRIGGER tg_forecast_run_bat_bien BEFORE UPDATE OR DELETE ON fc.forecast_run FOR EACH ROW EXECUTE FUNCTION fc.chan_sua_du_bao();

    CREATE OR REPLACE FUNCTION fc.chan_sua_kich_ban() RETURNS trigger LANGUAGE plpgsql AS $fn$
    BEGIN
      RAISE EXCEPTION 'fc.scenario là bất biến' USING ERRCODE = 'check_violation';
    END $fn$;
    CREATE TRIGGER tg_scenario_bat_bien BEFORE UPDATE OR DELETE ON fc.scenario FOR EACH ROW EXECUTE FUNCTION fc.chan_sua_kich_ban();

    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT USAGE ON SCHEMA fc TO aito_app;
        GRANT SELECT, INSERT, UPDATE ON ALL TABLES IN SCHEMA fc TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    -- Xóa vĩnh viễn (QĐ chủ dự án 24/11/2026, 2a): xóa HẲN một đối tượng cùng mọi thứ thuộc về nó, kể cả số liệu đo trong PostgreSQL.
    -- Trả về bản sao lưu (jsonb: mọi dòng đã xóa theo bảng) + danh sách phép đo để lớp ứng dụng xóa tiếp trong ClickHouse.
    -- Ứng dụng GHI TỆP SAO LƯU rồi mới cam kết giao dịch → không bao giờ xóa mà chưa sao lưu được.
    -- SECURITY DEFINER + session_replication_role=replica: vượt các trigger "bất biến" của sổ mẫu/nhật ký lô CHỈ trong hàm này;
    -- thứ tự xóa con → cha nên không để lại dòng mồ côi. Nhật ký kiểm toán (ops.audit_event) KHÔNG xóa.
    CREATE OR REPLACE FUNCTION ops.xoa_vinh_vien(p_kind text, p_id uuid) RETURNS jsonb
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
    DECLARE
      v_backup jsonb := '{}'::jsonb;
      v_rows jsonb;
      r record;
    BEGIN
      IF p_kind NOT IN ('CUSTOMER','PROJECT','ACCOUNT','DATALOGGER','SENSOR','CHANNEL','WORK_ORDER','MAINTENANCE_PLAN','ANALYSIS_RUN') THEN
        RAISE EXCEPTION 'Loại không hợp lệ: %', p_kind USING ERRCODE = 'check_violation';
      END IF;
      SET LOCAL session_replication_role = replica;

      DROP TABLE IF EXISTS xvv_customer, xvv_project, xvv_account, xvv_logger, xvv_channel, xvv_station, xvv_point, xvv_meas, xvv_sensor,
        xvv_element, xvv_formula, xvv_rule, xvv_episode, xvv_run, xvv_case, xvv_wo, xvv_plan, xvv_source, xvv_batch, xvv_identity;
      CREATE TEMP TABLE xvv_customer(id uuid PRIMARY KEY) ON COMMIT DROP;  CREATE TEMP TABLE xvv_project(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_account(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_logger(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_channel(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_station(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_point(id uuid PRIMARY KEY) ON COMMIT DROP;     CREATE TEMP TABLE xvv_meas(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_sensor(id uuid PRIMARY KEY) ON COMMIT DROP;    CREATE TEMP TABLE xvv_element(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_formula(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_rule(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_episode(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_run(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_case(id uuid PRIMARY KEY) ON COMMIT DROP;      CREATE TEMP TABLE xvv_wo(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_plan(id uuid PRIMARY KEY) ON COMMIT DROP;      CREATE TEMP TABLE xvv_source(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_batch(id uuid PRIMARY KEY) ON COMMIT DROP;     CREATE TEMP TABLE xvv_identity(id uuid PRIMARY KEY) ON COMMIT DROP;

      -- ---------------------------------------------------------------- 1. tập đối tượng theo loại
      IF p_kind = 'CUSTOMER' THEN
        INSERT INTO xvv_customer VALUES (p_id);
        INSERT INTO xvv_project SELECT project_id FROM core.project WHERE customer_id = p_id;
        INSERT INTO xvv_account SELECT account_id FROM auth.account WHERE customer_id = p_id;
      ELSIF p_kind = 'PROJECT' THEN
        INSERT INTO xvv_project VALUES (p_id);
      ELSIF p_kind = 'ACCOUNT' THEN
        INSERT INTO xvv_account VALUES (p_id);
      ELSIF p_kind = 'SENSOR' THEN
        INSERT INTO xvv_point VALUES (p_id);
      ELSIF p_kind = 'DATALOGGER' THEN
        INSERT INTO xvv_logger VALUES (p_id);
        INSERT INTO xvv_channel SELECT channel_id FROM core.physical_channel WHERE datalogger_id = p_id;
        -- chuỗi thô chỉ từng nối vào kênh của datalogger này và không thuộc cảm biến nào (khai báo cũ / số đọc chưa lắp cảm biến)
        INSERT INTO xvv_meas SELECT DISTINCT m.measurement_id FROM core.source_mapping_version mv JOIN core.measurement m ON m.measurement_id = mv.measurement_id
          WHERE mv.channel_id IN (SELECT id FROM xvv_channel) AND m.point_id IS NULL
            AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.measurement_id = m.measurement_id AND o.channel_id NOT IN (SELECT id FROM xvv_channel))
          ON CONFLICT DO NOTHING;
      ELSIF p_kind = 'CHANNEL' THEN
        -- số đọc thô (không thuộc cảm biến) đã bị xóa khỏi kênh này và không từng nối kênh khác
        INSERT INTO xvv_meas SELECT DISTINCT m.measurement_id FROM core.source_mapping_version mv JOIN core.measurement m ON m.measurement_id = mv.measurement_id
          WHERE mv.channel_id = p_id AND m.point_id IS NULL AND m.deleted_at IS NOT NULL
            AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.measurement_id = m.measurement_id AND o.channel_id IS DISTINCT FROM p_id);
      ELSIF p_kind = 'WORK_ORDER' THEN
        INSERT INTO xvv_wo VALUES (p_id);
      ELSIF p_kind = 'MAINTENANCE_PLAN' THEN
        INSERT INTO xvv_plan VALUES (p_id);
        INSERT INTO xvv_wo SELECT work_order_id FROM mnt.work_order WHERE plan_id = p_id;
      ELSIF p_kind = 'ANALYSIS_RUN' THEN
        INSERT INTO xvv_run VALUES (p_id);
      END IF;

      -- ---------------------------------------------------------------- 2. bao đóng theo quan hệ
      INSERT INTO xvv_point SELECT point_id FROM core.monitoring_point WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_meas SELECT measurement_id FROM core.measurement WHERE project_id IN (SELECT id FROM xvv_project) OR point_id IN (SELECT id FROM xvv_point) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_station SELECT station_id FROM core.station WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_logger SELECT a.device_id FROM core.station_device_assignment a WHERE a.device_kind = 'DATALOGGER' AND a.station_id IN (SELECT id FROM xvv_station)
        AND NOT EXISTS (SELECT 1 FROM core.station_device_assignment o JOIN core.station s ON s.station_id = o.station_id
                        WHERE o.device_id = a.device_id AND s.project_id NOT IN (SELECT id FROM xvv_project)) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_channel SELECT channel_id FROM core.physical_channel WHERE datalogger_id IN (SELECT id FROM xvv_logger) ON CONFLICT DO NOTHING;
      -- serial cảm biến chỉ từng lắp tại các vị trí bị xóa
      INSERT INTO xvv_sensor SELECT DISTINCT i.sensor_id FROM core.installation_version i WHERE i.point_id IN (SELECT id FROM xvv_point)
        AND NOT EXISTS (SELECT 1 FROM core.installation_version o WHERE o.sensor_id = i.sensor_id AND o.point_id NOT IN (SELECT id FROM xvv_point)) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_element SELECT element_id FROM core.measurement_element WHERE sensor_id IN (SELECT id FROM xvv_sensor);
      INSERT INTO xvv_formula SELECT formula_id FROM eng.formula_version WHERE project_id IN (SELECT id FROM xvv_project) OR sensor_id IN (SELECT id FROM xvv_sensor)
        OR output_measurement_id IN (SELECT id FROM xvv_meas) OR frequency_measurement_id IN (SELECT id FROM xvv_meas) OR temperature_measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_rule SELECT rule_id FROM alm.threshold_rule WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_episode SELECT episode_id FROM alm.episode WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_run SELECT run_id FROM ana.analysis_run WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_case SELECT case_id FROM ana.anomaly_case WHERE run_id IN (SELECT id FROM xvv_run) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_plan SELECT plan_id FROM mnt.plan WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_wo SELECT work_order_id FROM mnt.work_order WHERE project_id IN (SELECT id FROM xvv_project) OR point_id IN (SELECT id FROM xvv_point)
        OR plan_id IN (SELECT id FROM xvv_plan) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_source SELECT DISTINCT signal_source_id FROM core.source_mapping_version
        WHERE measurement_id IN (SELECT id FROM xvv_meas) OR channel_id IN (SELECT id FROM xvv_channel) OR sensor_id IN (SELECT id FROM xvv_sensor);
      INSERT INTO xvv_source SELECT signal_source_id FROM core.signal_source WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_identity SELECT source_identity_id FROM core.source_identity WHERE project_id IN (SELECT id FROM xvv_project);
      INSERT INTO xvv_batch SELECT DISTINCT batch_id FROM ingest.sample_ledger WHERE measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_batch SELECT batch_id FROM ingest.batch_journal WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_account SELECT a.account_id FROM auth.account a WHERE a.customer_id IN (SELECT id FROM xvv_customer) ON CONFLICT DO NOTHING;

      -- ---------------------------------------------------------------- 3. sao lưu + xóa (con → cha)
      FOR r IN SELECT * FROM (VALUES
        -- 28/11: nền phân tích – dự báo (schema fc, FC_001)
        (-17, 'fc.forecast_run',          'project_id IN (SELECT id FROM xvv_project) OR model_id IN (SELECT model_id FROM fc.model_version WHERE measurement_id IN (SELECT id FROM xvv_meas))'),
        (-16, 'fc.model_version',         'project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas)'),
        (-15, 'fc.scenario',              'project_id IN (SELECT id FROM xvv_project)'),
        (-14, 'fc.job',                   'project_id IN (SELECT id FROM xvv_project)'),
        (-13, 'fc.series_role',           'project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas)'),
        (-12, 'fc.manual_correction',     'project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas)'),
        (-11, 'fc.survey_epoch',          'project_id IN (SELECT id FROM xvv_project)'),
        (-10, 'fc.load_event',            'project_id IN (SELECT id FROM xvv_project)'),
        (-9,  'fc.structure_profile',     'project_id IN (SELECT id FROM xvv_project)'),
        (-8,  'fc.manual_source',         'project_id IN (SELECT id FROM xvv_project)'),
        -- 25/11: truyền dữ liệu về cơ quan (xfer), gateway WECON, máy thu thập tự đăng ký của dự án bị xóa (máy tự đăng ký lại ở trạng thái chưa gán)
        (-7, 'xfer.log',                  'project_id IN (SELECT id FROM xvv_project) OR destination_id IN (SELECT destination_id FROM xfer.destination WHERE project_id IN (SELECT id FROM xvv_project))'),
        (-6, 'xfer.item',                 'measurement_id IN (SELECT id FROM xvv_meas) OR destination_id IN (SELECT destination_id FROM xfer.destination WHERE project_id IN (SELECT id FROM xvv_project))'),
        (-5, 'xfer.destination',          'project_id IN (SELECT id FROM xvv_project)'),
        (-4, 'ops.gateway_sequence',      'gateway_id IN (SELECT gateway_id FROM core.gateway WHERE project_id IN (SELECT id FROM xvv_project))'),
        (-3, 'core.gateway',              'project_id IN (SELECT id FROM xvv_project)'),
        (-2, 'ops.edge_machine',          'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (1,  'ana.anomaly_review',        'case_id IN (SELECT id FROM xvv_case)'),
        (2,  'ana.anomaly_case',          'case_id IN (SELECT id FROM xvv_case)'),
        (3,  'ana.analysis_run',          'run_id IN (SELECT id FROM xvv_run)'),
        (4,  'alm.read_receipt',          'episode_id IN (SELECT id FROM xvv_episode) OR account_id IN (SELECT id FROM xvv_account)'),
        (5,  'alm.notification',          'episode_id IN (SELECT id FROM xvv_episode) OR project_id IN (SELECT id FROM xvv_project)'),
        (6,  'alm.transition',            'episode_id IN (SELECT id FROM xvv_episode) OR rule_id IN (SELECT id FROM xvv_rule)'),
        (7,  'alm.episode',               'episode_id IN (SELECT id FROM xvv_episode)'),
        (8,  'alm.evaluation',            'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project) OR rule_id IN (SELECT id FROM xvv_rule)'),
        (9,  'alm.measurement_state',     'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project)'),
        (10, 'alm.threshold_rule',        'rule_id IN (SELECT id FROM xvv_rule)'),
        (11, 'eng.calculation_run',       'formula_id IN (SELECT id FROM xvv_formula) OR project_id IN (SELECT id FROM xvv_project)'),
        (12, 'eng.formula_watermark',     'formula_id IN (SELECT id FROM xvv_formula)'),
        (13, 'eng.formula_version',       'formula_id IN (SELECT id FROM xvv_formula)'),
        (14, 'eng.baseline_version',      'measurement_id IN (SELECT id FROM xvv_meas)'),
        (15, 'eng.calibration_version',   'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (16, 'eng.zero_reading',          'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (17, 'geo.depth_position',        'point_id IN (SELECT id FROM xvv_point) OR sensor_id IN (SELECT id FROM xvv_sensor) OR project_id IN (SELECT id FROM xvv_project)'),
        (18, 'geo.geometry_version',      'object_id IN (SELECT id FROM xvv_point) OR object_id IN (SELECT id FROM xvv_station) OR project_id IN (SELECT id FROM xvv_project)'),
        (19, 'geo.import_batch',          'project_id IN (SELECT id FROM xvv_project)'),
        (20, 'mnt.evidence',              'work_order_id IN (SELECT id FROM xvv_wo) OR project_id IN (SELECT id FROM xvv_project)'),
        (21, 'mnt.work_order',            'work_order_id IN (SELECT id FROM xvv_wo)'),
        (22, 'mnt.plan',                  'plan_id IN (SELECT id FROM xvv_plan)'),
        (23, 'ingest.sample_conflict',    'measurement_id IN (SELECT id FROM xvv_meas)'),
        (24, 'ingest.sample_ledger',      'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project)'),
        (25, 'ingest.outbox',             'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (26, 'ingest.sample_conflict',    'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (27, 'ingest.batch_journal',      'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (28, 'ingest.raw_artifact',       'project_id IN (SELECT id FROM xvv_project)'),
        (29, 'ingest.unregistered_device','project_id IN (SELECT id FROM xvv_project)'),
        (30, 'core.source_mapping_version','measurement_id IN (SELECT id FROM xvv_meas) OR channel_id IN (SELECT id FROM xvv_channel) OR sensor_id IN (SELECT id FROM xvv_sensor)'),
        (31, 'core.signal_source',        'signal_source_id IN (SELECT id FROM xvv_source) AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.signal_source_id = t.signal_source_id)'),
        (32, 'core.installation_version', 'point_id IN (SELECT id FROM xvv_point) OR sensor_id IN (SELECT id FROM xvv_sensor)'),
        (33, 'core.measurement_element',  'element_id IN (SELECT id FROM xvv_element)'),
        (34, 'core.physical_sensor',      'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (35, 'core.measurement',          'measurement_id IN (SELECT id FROM xvv_meas)'),
        (36, 'core.monitoring_point',     'point_id IN (SELECT id FROM xvv_point)'),
        (37, 'ops.collector_health',      'project_id IN (SELECT id FROM xvv_project)'),
        (38, 'ops.edge_diagnostic',       'project_id IN (SELECT id FROM xvv_project)'),
        (39, 'core.collector',            'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (40, 'core.source_identity',      'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (41, 'core.station_device_assignment', 'device_id IN (SELECT id FROM xvv_logger) OR station_id IN (SELECT id FROM xvv_station)'),
        (42, 'core.physical_channel',     'channel_id IN (SELECT id FROM xvv_channel)'),
        (43, 'core.datalogger',           'datalogger_id IN (SELECT id FROM xvv_logger)'),
        (44, 'core.station',              'station_id IN (SELECT id FROM xvv_station)'),
        (45, 'auth.project_grant',        'account_id IN (SELECT id FROM xvv_account) OR project_id IN (SELECT id FROM xvv_project)'),
        (46, 'auth.account',              'account_id IN (SELECT id FROM xvv_account)'),
        (47, 'core.project',              'project_id IN (SELECT id FROM xvv_project)'),
        (48, 'core.customer',             'customer_id IN (SELECT id FROM xvv_customer)')
      ) AS x(n, bang, dk) ORDER BY n
      LOOP
        EXECUTE format('SELECT coalesce(jsonb_agg(to_jsonb(t)), ''[]''::jsonb) FROM %s t WHERE %s', r.bang, r.dk) INTO v_rows;
        IF jsonb_array_length(v_rows) > 0 THEN
          EXECUTE format('DELETE FROM %s t WHERE %s', r.bang, r.dk);
          v_backup := jsonb_set(v_backup, ARRAY[r.bang], coalesce(v_backup -> r.bang, '[]'::jsonb) || v_rows);
        END IF;
      END LOOP;

      RETURN jsonb_build_object('kind', p_kind, 'id', p_id, 'at', now(), 'tables', v_backup,
        'measurements', (SELECT coalesce(jsonb_agg(id), '[]'::jsonb) FROM xvv_meas),
        'projects', (SELECT coalesce(jsonb_agg(id), '[]'::jsonb) FROM xvv_project));
    END $fn$;

    REVOKE ALL ON FUNCTION ops.xoa_vinh_vien(text, uuid) FROM PUBLIC;
    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT EXECUTE ON FUNCTION ops.xoa_vinh_vien(text, uuid) TO aito_app;
        GRANT SELECT, INSERT, UPDATE ON ops.trash_item TO aito_app;
        GRANT DELETE ON core.physical_channel TO aito_app; -- bớt kênh CHƯA từng dùng khi sửa datalogger
        GRANT DELETE ON xfer.item TO aito_app; -- bỏ cảm biến khỏi danh sách gửi
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128093015_FC_001_NenDuBao') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261128093015_FC_001_NenDuBao', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128104211_FC_002_ThuocTinhDiem') THEN
    CREATE TABLE fc.point_attr (
        attr_id uuid NOT NULL,
        project_id uuid NOT NULL,
        point_id uuid NOT NULL,
        x double precision,
        y double precision,
        z double precision,
        crs_code text,
        section_code text,
        offset_m double precision,
        chainage text,
        zone text,
        recorded_at timestamp with time zone NOT NULL,
        superseded_at timestamp with time zone,
        created_by text NOT NULL,
        change_reason text NOT NULL,
        CONSTRAINT pk_point_attr PRIMARY KEY (attr_id),
        CONSTRAINT fk_point_attr_monitoring_point_point_id FOREIGN KEY (point_id) REFERENCES core.monitoring_point (point_id) ON DELETE RESTRICT,
        CONSTRAINT fk_point_attr_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128104211_FC_002_ThuocTinhDiem') THEN
    CREATE UNIQUE INDEX ix_point_attr_point_id ON fc.point_attr (point_id) WHERE superseded_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128104211_FC_002_ThuocTinhDiem') THEN
    CREATE INDEX ix_point_attr_project_id_section_code ON fc.point_attr (project_id, section_code);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128104211_FC_002_ThuocTinhDiem') THEN
    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT SELECT, INSERT, UPDATE ON fc.point_attr TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128104211_FC_002_ThuocTinhDiem') THEN
    -- Xóa vĩnh viễn (QĐ chủ dự án 24/11/2026, 2a): xóa HẲN một đối tượng cùng mọi thứ thuộc về nó, kể cả số liệu đo trong PostgreSQL.
    -- Trả về bản sao lưu (jsonb: mọi dòng đã xóa theo bảng) + danh sách phép đo để lớp ứng dụng xóa tiếp trong ClickHouse.
    -- Ứng dụng GHI TỆP SAO LƯU rồi mới cam kết giao dịch → không bao giờ xóa mà chưa sao lưu được.
    -- SECURITY DEFINER + session_replication_role=replica: vượt các trigger "bất biến" của sổ mẫu/nhật ký lô CHỈ trong hàm này;
    -- thứ tự xóa con → cha nên không để lại dòng mồ côi. Nhật ký kiểm toán (ops.audit_event) KHÔNG xóa.
    CREATE OR REPLACE FUNCTION ops.xoa_vinh_vien(p_kind text, p_id uuid) RETURNS jsonb
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
    DECLARE
      v_backup jsonb := '{}'::jsonb;
      v_rows jsonb;
      r record;
    BEGIN
      IF p_kind NOT IN ('CUSTOMER','PROJECT','ACCOUNT','DATALOGGER','SENSOR','CHANNEL','WORK_ORDER','MAINTENANCE_PLAN','ANALYSIS_RUN') THEN
        RAISE EXCEPTION 'Loại không hợp lệ: %', p_kind USING ERRCODE = 'check_violation';
      END IF;
      SET LOCAL session_replication_role = replica;

      DROP TABLE IF EXISTS xvv_customer, xvv_project, xvv_account, xvv_logger, xvv_channel, xvv_station, xvv_point, xvv_meas, xvv_sensor,
        xvv_element, xvv_formula, xvv_rule, xvv_episode, xvv_run, xvv_case, xvv_wo, xvv_plan, xvv_source, xvv_batch, xvv_identity;
      CREATE TEMP TABLE xvv_customer(id uuid PRIMARY KEY) ON COMMIT DROP;  CREATE TEMP TABLE xvv_project(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_account(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_logger(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_channel(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_station(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_point(id uuid PRIMARY KEY) ON COMMIT DROP;     CREATE TEMP TABLE xvv_meas(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_sensor(id uuid PRIMARY KEY) ON COMMIT DROP;    CREATE TEMP TABLE xvv_element(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_formula(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_rule(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_episode(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_run(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_case(id uuid PRIMARY KEY) ON COMMIT DROP;      CREATE TEMP TABLE xvv_wo(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_plan(id uuid PRIMARY KEY) ON COMMIT DROP;      CREATE TEMP TABLE xvv_source(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_batch(id uuid PRIMARY KEY) ON COMMIT DROP;     CREATE TEMP TABLE xvv_identity(id uuid PRIMARY KEY) ON COMMIT DROP;

      -- ---------------------------------------------------------------- 1. tập đối tượng theo loại
      IF p_kind = 'CUSTOMER' THEN
        INSERT INTO xvv_customer VALUES (p_id);
        INSERT INTO xvv_project SELECT project_id FROM core.project WHERE customer_id = p_id;
        INSERT INTO xvv_account SELECT account_id FROM auth.account WHERE customer_id = p_id;
      ELSIF p_kind = 'PROJECT' THEN
        INSERT INTO xvv_project VALUES (p_id);
      ELSIF p_kind = 'ACCOUNT' THEN
        INSERT INTO xvv_account VALUES (p_id);
      ELSIF p_kind = 'SENSOR' THEN
        INSERT INTO xvv_point VALUES (p_id);
      ELSIF p_kind = 'DATALOGGER' THEN
        INSERT INTO xvv_logger VALUES (p_id);
        INSERT INTO xvv_channel SELECT channel_id FROM core.physical_channel WHERE datalogger_id = p_id;
        -- chuỗi thô chỉ từng nối vào kênh của datalogger này và không thuộc cảm biến nào (khai báo cũ / số đọc chưa lắp cảm biến)
        INSERT INTO xvv_meas SELECT DISTINCT m.measurement_id FROM core.source_mapping_version mv JOIN core.measurement m ON m.measurement_id = mv.measurement_id
          WHERE mv.channel_id IN (SELECT id FROM xvv_channel) AND m.point_id IS NULL
            AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.measurement_id = m.measurement_id AND o.channel_id NOT IN (SELECT id FROM xvv_channel))
          ON CONFLICT DO NOTHING;
      ELSIF p_kind = 'CHANNEL' THEN
        -- số đọc thô (không thuộc cảm biến) đã bị xóa khỏi kênh này và không từng nối kênh khác
        INSERT INTO xvv_meas SELECT DISTINCT m.measurement_id FROM core.source_mapping_version mv JOIN core.measurement m ON m.measurement_id = mv.measurement_id
          WHERE mv.channel_id = p_id AND m.point_id IS NULL AND m.deleted_at IS NOT NULL
            AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.measurement_id = m.measurement_id AND o.channel_id IS DISTINCT FROM p_id);
      ELSIF p_kind = 'WORK_ORDER' THEN
        INSERT INTO xvv_wo VALUES (p_id);
      ELSIF p_kind = 'MAINTENANCE_PLAN' THEN
        INSERT INTO xvv_plan VALUES (p_id);
        INSERT INTO xvv_wo SELECT work_order_id FROM mnt.work_order WHERE plan_id = p_id;
      ELSIF p_kind = 'ANALYSIS_RUN' THEN
        INSERT INTO xvv_run VALUES (p_id);
      END IF;

      -- ---------------------------------------------------------------- 2. bao đóng theo quan hệ
      INSERT INTO xvv_point SELECT point_id FROM core.monitoring_point WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_meas SELECT measurement_id FROM core.measurement WHERE project_id IN (SELECT id FROM xvv_project) OR point_id IN (SELECT id FROM xvv_point) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_station SELECT station_id FROM core.station WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_logger SELECT a.device_id FROM core.station_device_assignment a WHERE a.device_kind = 'DATALOGGER' AND a.station_id IN (SELECT id FROM xvv_station)
        AND NOT EXISTS (SELECT 1 FROM core.station_device_assignment o JOIN core.station s ON s.station_id = o.station_id
                        WHERE o.device_id = a.device_id AND s.project_id NOT IN (SELECT id FROM xvv_project)) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_channel SELECT channel_id FROM core.physical_channel WHERE datalogger_id IN (SELECT id FROM xvv_logger) ON CONFLICT DO NOTHING;
      -- serial cảm biến chỉ từng lắp tại các vị trí bị xóa
      INSERT INTO xvv_sensor SELECT DISTINCT i.sensor_id FROM core.installation_version i WHERE i.point_id IN (SELECT id FROM xvv_point)
        AND NOT EXISTS (SELECT 1 FROM core.installation_version o WHERE o.sensor_id = i.sensor_id AND o.point_id NOT IN (SELECT id FROM xvv_point)) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_element SELECT element_id FROM core.measurement_element WHERE sensor_id IN (SELECT id FROM xvv_sensor);
      INSERT INTO xvv_formula SELECT formula_id FROM eng.formula_version WHERE project_id IN (SELECT id FROM xvv_project) OR sensor_id IN (SELECT id FROM xvv_sensor)
        OR output_measurement_id IN (SELECT id FROM xvv_meas) OR frequency_measurement_id IN (SELECT id FROM xvv_meas) OR temperature_measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_rule SELECT rule_id FROM alm.threshold_rule WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_episode SELECT episode_id FROM alm.episode WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_run SELECT run_id FROM ana.analysis_run WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_case SELECT case_id FROM ana.anomaly_case WHERE run_id IN (SELECT id FROM xvv_run) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_plan SELECT plan_id FROM mnt.plan WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_wo SELECT work_order_id FROM mnt.work_order WHERE project_id IN (SELECT id FROM xvv_project) OR point_id IN (SELECT id FROM xvv_point)
        OR plan_id IN (SELECT id FROM xvv_plan) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_source SELECT DISTINCT signal_source_id FROM core.source_mapping_version
        WHERE measurement_id IN (SELECT id FROM xvv_meas) OR channel_id IN (SELECT id FROM xvv_channel) OR sensor_id IN (SELECT id FROM xvv_sensor);
      INSERT INTO xvv_source SELECT signal_source_id FROM core.signal_source WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_identity SELECT source_identity_id FROM core.source_identity WHERE project_id IN (SELECT id FROM xvv_project);
      INSERT INTO xvv_batch SELECT DISTINCT batch_id FROM ingest.sample_ledger WHERE measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_batch SELECT batch_id FROM ingest.batch_journal WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_account SELECT a.account_id FROM auth.account a WHERE a.customer_id IN (SELECT id FROM xvv_customer) ON CONFLICT DO NOTHING;

      -- ---------------------------------------------------------------- 3. sao lưu + xóa (con → cha)
      FOR r IN SELECT * FROM (VALUES
        -- 28/11: nền phân tích – dự báo (schema fc, FC_001)
        (-18, 'fc.point_attr',            'project_id IN (SELECT id FROM xvv_project) OR point_id IN (SELECT id FROM xvv_point)'),
        (-17, 'fc.forecast_run',          'project_id IN (SELECT id FROM xvv_project) OR model_id IN (SELECT model_id FROM fc.model_version WHERE measurement_id IN (SELECT id FROM xvv_meas))'),
        (-16, 'fc.model_version',         'project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas)'),
        (-15, 'fc.scenario',              'project_id IN (SELECT id FROM xvv_project)'),
        (-14, 'fc.job',                   'project_id IN (SELECT id FROM xvv_project)'),
        (-13, 'fc.series_role',           'project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas)'),
        (-12, 'fc.manual_correction',     'project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas)'),
        (-11, 'fc.survey_epoch',          'project_id IN (SELECT id FROM xvv_project)'),
        (-10, 'fc.load_event',            'project_id IN (SELECT id FROM xvv_project)'),
        (-9,  'fc.structure_profile',     'project_id IN (SELECT id FROM xvv_project)'),
        (-8,  'fc.manual_source',         'project_id IN (SELECT id FROM xvv_project)'),
        -- 25/11: truyền dữ liệu về cơ quan (xfer), gateway WECON, máy thu thập tự đăng ký của dự án bị xóa (máy tự đăng ký lại ở trạng thái chưa gán)
        (-7, 'xfer.log',                  'project_id IN (SELECT id FROM xvv_project) OR destination_id IN (SELECT destination_id FROM xfer.destination WHERE project_id IN (SELECT id FROM xvv_project))'),
        (-6, 'xfer.item',                 'measurement_id IN (SELECT id FROM xvv_meas) OR destination_id IN (SELECT destination_id FROM xfer.destination WHERE project_id IN (SELECT id FROM xvv_project))'),
        (-5, 'xfer.destination',          'project_id IN (SELECT id FROM xvv_project)'),
        (-4, 'ops.gateway_sequence',      'gateway_id IN (SELECT gateway_id FROM core.gateway WHERE project_id IN (SELECT id FROM xvv_project))'),
        (-3, 'core.gateway',              'project_id IN (SELECT id FROM xvv_project)'),
        (-2, 'ops.edge_machine',          'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (1,  'ana.anomaly_review',        'case_id IN (SELECT id FROM xvv_case)'),
        (2,  'ana.anomaly_case',          'case_id IN (SELECT id FROM xvv_case)'),
        (3,  'ana.analysis_run',          'run_id IN (SELECT id FROM xvv_run)'),
        (4,  'alm.read_receipt',          'episode_id IN (SELECT id FROM xvv_episode) OR account_id IN (SELECT id FROM xvv_account)'),
        (5,  'alm.notification',          'episode_id IN (SELECT id FROM xvv_episode) OR project_id IN (SELECT id FROM xvv_project)'),
        (6,  'alm.transition',            'episode_id IN (SELECT id FROM xvv_episode) OR rule_id IN (SELECT id FROM xvv_rule)'),
        (7,  'alm.episode',               'episode_id IN (SELECT id FROM xvv_episode)'),
        (8,  'alm.evaluation',            'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project) OR rule_id IN (SELECT id FROM xvv_rule)'),
        (9,  'alm.measurement_state',     'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project)'),
        (10, 'alm.threshold_rule',        'rule_id IN (SELECT id FROM xvv_rule)'),
        (11, 'eng.calculation_run',       'formula_id IN (SELECT id FROM xvv_formula) OR project_id IN (SELECT id FROM xvv_project)'),
        (12, 'eng.formula_watermark',     'formula_id IN (SELECT id FROM xvv_formula)'),
        (13, 'eng.formula_version',       'formula_id IN (SELECT id FROM xvv_formula)'),
        (14, 'eng.baseline_version',      'measurement_id IN (SELECT id FROM xvv_meas)'),
        (15, 'eng.calibration_version',   'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (16, 'eng.zero_reading',          'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (17, 'geo.depth_position',        'point_id IN (SELECT id FROM xvv_point) OR sensor_id IN (SELECT id FROM xvv_sensor) OR project_id IN (SELECT id FROM xvv_project)'),
        (18, 'geo.geometry_version',      'object_id IN (SELECT id FROM xvv_point) OR object_id IN (SELECT id FROM xvv_station) OR project_id IN (SELECT id FROM xvv_project)'),
        (19, 'geo.import_batch',          'project_id IN (SELECT id FROM xvv_project)'),
        (20, 'mnt.evidence',              'work_order_id IN (SELECT id FROM xvv_wo) OR project_id IN (SELECT id FROM xvv_project)'),
        (21, 'mnt.work_order',            'work_order_id IN (SELECT id FROM xvv_wo)'),
        (22, 'mnt.plan',                  'plan_id IN (SELECT id FROM xvv_plan)'),
        (23, 'ingest.sample_conflict',    'measurement_id IN (SELECT id FROM xvv_meas)'),
        (24, 'ingest.sample_ledger',      'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project)'),
        (25, 'ingest.outbox',             'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (26, 'ingest.sample_conflict',    'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (27, 'ingest.batch_journal',      'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (28, 'ingest.raw_artifact',       'project_id IN (SELECT id FROM xvv_project)'),
        (29, 'ingest.unregistered_device','project_id IN (SELECT id FROM xvv_project)'),
        (30, 'core.source_mapping_version','measurement_id IN (SELECT id FROM xvv_meas) OR channel_id IN (SELECT id FROM xvv_channel) OR sensor_id IN (SELECT id FROM xvv_sensor)'),
        (31, 'core.signal_source',        'signal_source_id IN (SELECT id FROM xvv_source) AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.signal_source_id = t.signal_source_id)'),
        (32, 'core.installation_version', 'point_id IN (SELECT id FROM xvv_point) OR sensor_id IN (SELECT id FROM xvv_sensor)'),
        (33, 'core.measurement_element',  'element_id IN (SELECT id FROM xvv_element)'),
        (34, 'core.physical_sensor',      'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (35, 'core.measurement',          'measurement_id IN (SELECT id FROM xvv_meas)'),
        (36, 'core.monitoring_point',     'point_id IN (SELECT id FROM xvv_point)'),
        (37, 'ops.collector_health',      'project_id IN (SELECT id FROM xvv_project)'),
        (38, 'ops.edge_diagnostic',       'project_id IN (SELECT id FROM xvv_project)'),
        (39, 'core.collector',            'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (40, 'core.source_identity',      'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (41, 'core.station_device_assignment', 'device_id IN (SELECT id FROM xvv_logger) OR station_id IN (SELECT id FROM xvv_station)'),
        (42, 'core.physical_channel',     'channel_id IN (SELECT id FROM xvv_channel)'),
        (43, 'core.datalogger',           'datalogger_id IN (SELECT id FROM xvv_logger)'),
        (44, 'core.station',              'station_id IN (SELECT id FROM xvv_station)'),
        (45, 'auth.project_grant',        'account_id IN (SELECT id FROM xvv_account) OR project_id IN (SELECT id FROM xvv_project)'),
        (46, 'auth.account',              'account_id IN (SELECT id FROM xvv_account)'),
        (47, 'core.project',              'project_id IN (SELECT id FROM xvv_project)'),
        (48, 'core.customer',             'customer_id IN (SELECT id FROM xvv_customer)')
      ) AS x(n, bang, dk) ORDER BY n
      LOOP
        EXECUTE format('SELECT coalesce(jsonb_agg(to_jsonb(t)), ''[]''::jsonb) FROM %s t WHERE %s', r.bang, r.dk) INTO v_rows;
        IF jsonb_array_length(v_rows) > 0 THEN
          EXECUTE format('DELETE FROM %s t WHERE %s', r.bang, r.dk);
          v_backup := jsonb_set(v_backup, ARRAY[r.bang], coalesce(v_backup -> r.bang, '[]'::jsonb) || v_rows);
        END IF;
      END LOOP;

      RETURN jsonb_build_object('kind', p_kind, 'id', p_id, 'at', now(), 'tables', v_backup,
        'measurements', (SELECT coalesce(jsonb_agg(id), '[]'::jsonb) FROM xvv_meas),
        'projects', (SELECT coalesce(jsonb_agg(id), '[]'::jsonb) FROM xvv_project));
    END $fn$;

    REVOKE ALL ON FUNCTION ops.xoa_vinh_vien(text, uuid) FROM PUBLIC;
    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT EXECUTE ON FUNCTION ops.xoa_vinh_vien(text, uuid) TO aito_app;
        GRANT SELECT, INSERT, UPDATE ON ops.trash_item TO aito_app;
        GRANT DELETE ON core.physical_channel TO aito_app; -- bớt kênh CHƯA từng dùng khi sửa datalogger
        GRANT DELETE ON xfer.item TO aito_app; -- bỏ cảm biến khỏi danh sách gửi
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261128104211_FC_002_ThuocTinhDiem') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261128104211_FC_002_ThuocTinhDiem', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129065534_GC_001_AitoGeoConvert') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'gc') THEN
            CREATE SCHEMA gc;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129065534_GC_001_AitoGeoConvert') THEN
    CREATE TABLE gc.file (
        file_id uuid NOT NULL,
        project_id uuid NOT NULL,
        owner_id uuid NOT NULL,
        original_name text NOT NULL,
        relative_dir text,
        format text NOT NULL,
        byte_size bigint NOT NULL,
        sha256 text NOT NULL,
        mime_detected text,
        upload_status text NOT NULL,
        storage_key text NOT NULL,
        chunk_size integer NOT NULL,
        part_count integer NOT NULL,
        parts_received text NOT NULL,
        metadata jsonb,
        reject_reason text,
        created_at timestamp with time zone NOT NULL,
        expires_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_file PRIMARY KEY (file_id),
        CONSTRAINT ck_gc_file_status CHECK (upload_status IN ('UPLOADING','UPLOADED','REJECTED','EXPIRED')),
        CONSTRAINT fk_file_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129065534_GC_001_AitoGeoConvert') THEN
    CREATE TABLE gc.job (
        job_id uuid NOT NULL,
        project_id uuid NOT NULL,
        owner_id uuid NOT NULL,
        idempotency_key text NOT NULL,
        file_ids uuid[] NOT NULL,
        spec jsonb NOT NULL,
        status text NOT NULL,
        stage text,
        progress double precision NOT NULL,
        progress_note text,
        counts jsonb,
        warnings jsonb,
        errors jsonb,
        result_assets jsonb,
        verification jsonb,
        confirmations jsonb,
        cancel_requested boolean NOT NULL,
        attempt integer NOT NULL,
        worker_id text,
        heartbeat_at timestamp with time zone,
        created_at timestamp with time zone NOT NULL,
        started_at timestamp with time zone,
        completed_at timestamp with time zone,
        expires_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_job1 PRIMARY KEY (job_id),
        CONSTRAINT ck_gc_job_status CHECK (status IN ('UPLOADING','UPLOADED','INSPECTING','NEEDS_CONFIRMATION','READY','QUEUED','RUNNING','VERIFYING','COMPLETED','COMPLETED_WITH_WARNINGS','FAILED','CANCELLED')),
        CONSTRAINT fk_job_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129065534_GC_001_AitoGeoConvert') THEN
    CREATE INDEX ix_file_expires_at ON gc.file (expires_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129065534_GC_001_AitoGeoConvert') THEN
    CREATE INDEX ix_file_project_id_created_at ON gc.file (project_id, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129065534_GC_001_AitoGeoConvert') THEN
    CREATE UNIQUE INDEX ix_job_project_id_owner_id_idempotency_key ON gc.job (project_id, owner_id, idempotency_key);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129065534_GC_001_AitoGeoConvert') THEN
    CREATE INDEX ix_job_status_created_at1 ON gc.job (status, created_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129065534_GC_001_AitoGeoConvert') THEN
    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT USAGE ON SCHEMA gc TO aito_app;
        GRANT SELECT, INSERT, UPDATE ON ALL TABLES IN SCHEMA gc TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129065534_GC_001_AitoGeoConvert') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261129065534_GC_001_AitoGeoConvert', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129082845_AI_001_TroLyAi') THEN
    ALTER TABLE core.customer ADD ai_assistant_until timestamp with time zone;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129082845_AI_001_TroLyAi') THEN
    CREATE TABLE ops.assistant_usage (
        month date NOT NULL,
        customer_key text NOT NULL,
        questions integer NOT NULL,
        input_tokens bigint NOT NULL,
        output_tokens bigint NOT NULL,
        cache_read_tokens bigint NOT NULL,
        updated_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_assistant_usage PRIMARY KEY (month, customer_key)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129082845_AI_001_TroLyAi') THEN
    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT SELECT, INSERT, UPDATE ON ops.assistant_usage TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129082845_AI_001_TroLyAi') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261129082845_AI_001_TroLyAi', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129085446_AI_002_CauHoiTroLy') THEN
    CREATE TABLE ops.assistant_question (
        question_id uuid NOT NULL,
        at timestamp with time zone NOT NULL,
        role text NOT NULL,
        route text,
        question text NOT NULL,
        matched text,
        score double precision,
        helpful boolean,
        mode text NOT NULL,
        CONSTRAINT pk_assistant_question PRIMARY KEY (question_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129085446_AI_002_CauHoiTroLy') THEN
    CREATE INDEX ix_assistant_question_at ON ops.assistant_question (at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129085446_AI_002_CauHoiTroLy') THEN
    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT SELECT, INSERT ON ops.assistant_question TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129085446_AI_002_CauHoiTroLy') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261129085446_AI_002_CauHoiTroLy', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129103906_CAL_001_CheckPhieuHieuChuan') THEN
    CREATE TABLE eng.calibration_check (
        check_id uuid NOT NULL,
        project_id uuid NOT NULL,
        point_id uuid NOT NULL,
        signal_code text NOT NULL,
        method text NOT NULL,
        coefficients jsonb NOT NULL,
        reading_unit text NOT NULL,
        basis text NOT NULL,
        factory_zero double precision,
        rows jsonb NOT NULL,
        verdict text NOT NULL,
        max_diff_pct_fs double precision,
        diagnosis text,
        skip_reason text,
        at timestamp with time zone NOT NULL,
        actor text NOT NULL,
        CONSTRAINT pk_calibration_check PRIMARY KEY (check_id),
        CONSTRAINT ck_calibration_check_verdict CHECK (verdict IN ('PASS','WARN','FAIL','SKIPPED'))
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129103906_CAL_001_CheckPhieuHieuChuan') THEN
    CREATE INDEX ix_calibration_check_project_id_point_id_signal_code_at ON eng.calibration_check (project_id, point_id, signal_code, at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129103906_CAL_001_CheckPhieuHieuChuan') THEN
    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT SELECT, INSERT ON eng.calibration_check TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129103906_CAL_001_CheckPhieuHieuChuan') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261129103906_CAL_001_CheckPhieuHieuChuan', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129112854_PT_001_ThuatNguDaiLuong') THEN
    ALTER TABLE core.monitoring_point ADD quantity_term text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261129112854_PT_001_ThuatNguDaiLuong') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261129112854_PT_001_ThuatNguDaiLuong', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'ds') THEN
            CREATE SCHEMA ds;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE TABLE ds.analysis_run (
        run_id uuid NOT NULL,
        project_id uuid NOT NULL,
        dam_id uuid NOT NULL,
        module text NOT NULL,
        subject text NOT NULL,
        status text NOT NULL,
        algorithm_version text NOT NULL,
        config_revision integer NOT NULL,
        input_fingerprint text NOT NULL,
        data_from timestamp with time zone,
        data_to timestamp with time zone,
        calculated_at timestamp with time zone NOT NULL,
        result jsonb NOT NULL,
        created_by text NOT NULL,
        CONSTRAINT pk_analysis_run1 PRIMARY KEY (run_id),
        CONSTRAINT ck_ds_run_module CHECK (module IN ('HST','SEEPAGE','THERMAL','JOINT','STABILITY','SECTION_FEM','ARCH3D','WEDGE','EVIDENCE','DRAIN','FLOW','UPLIFT','EROSION')),
        CONSTRAINT fk_analysis_run_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE TABLE ds.attachment (
        attachment_id uuid NOT NULL,
        project_id uuid NOT NULL,
        event_id uuid,
        entry_id uuid,
        file_name text NOT NULL,
        content_type text NOT NULL,
        bytes bytea NOT NULL,
        sha256 text NOT NULL,
        uploaded_by text NOT NULL,
        at timestamp with time zone NOT NULL,
        CONSTRAINT pk_attachment PRIMARY KEY (attachment_id),
        CONSTRAINT fk_attachment_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE TABLE ds.dam_config (
        config_id uuid NOT NULL,
        project_id uuid NOT NULL,
        dam_id uuid NOT NULL,
        revision integer NOT NULL,
        config jsonb NOT NULL,
        recorded_at timestamp with time zone NOT NULL,
        superseded_at timestamp with time zone,
        created_by text NOT NULL,
        change_reason text NOT NULL,
        CONSTRAINT pk_dam_config PRIMARY KEY (config_id),
        CONSTRAINT fk_dam_config_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE TABLE ds.field_log (
        entry_id uuid NOT NULL,
        project_id uuid NOT NULL,
        dam_id uuid NOT NULL,
        event_id uuid,
        kind text NOT NULL,
        author text NOT NULL,
        text text NOT NULL,
        checklist jsonb,
        turbid_or_material boolean NOT NULL,
        sinkhole_or_wet_spot boolean NOT NULL,
        at timestamp with time zone NOT NULL,
        CONSTRAINT pk_field_log PRIMARY KEY (entry_id),
        CONSTRAINT ck_ds_field_kind CHECK (kind IN ('SHIFT','FIELD_CHECK')),
        CONSTRAINT fk_field_log_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE TABLE ds.notify_channel (
        channel_id uuid NOT NULL,
        project_id uuid NOT NULL,
        kind text NOT NULL,
        target text NOT NULL,
        label text NOT NULL,
        min_rank integer NOT NULL,
        is_backup boolean NOT NULL,
        enabled boolean NOT NULL,
        created_by text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        deleted_at timestamp with time zone,
        CONSTRAINT pk_notify_channel PRIMARY KEY (channel_id),
        CONSTRAINT ck_ds_channel_kind CHECK (kind IN ('EMAIL','TELEGRAM')),
        CONSTRAINT fk_notify_channel_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE TABLE ds.notify_delivery (
        delivery_id uuid NOT NULL,
        event_id uuid NOT NULL,
        project_id uuid NOT NULL,
        channel_id uuid,
        kind text NOT NULL,
        reason text NOT NULL,
        attempt integer NOT NULL,
        status text NOT NULL,
        error text,
        at timestamp with time zone NOT NULL,
        CONSTRAINT pk_notify_delivery PRIMARY KEY (delivery_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE TABLE ds.report (
        report_id uuid NOT NULL,
        project_id uuid NOT NULL,
        dam_id uuid NOT NULL,
        scope text NOT NULL,
        period_start timestamp with time zone NOT NULL,
        period_end timestamp with time zone NOT NULL,
        event_id uuid,
        version integer NOT NULL,
        layer text NOT NULL,
        format text NOT NULL,
        source_revisions jsonb NOT NULL,
        content bytea NOT NULL,
        sha256 text NOT NULL,
        generated_at timestamp with time zone NOT NULL,
        generated_by text NOT NULL,
        CONSTRAINT pk_report PRIMARY KEY (report_id),
        CONSTRAINT ck_ds_report_scope CHECK (scope IN ('SHIFT','DAY','MONTH','EVENT')),
        CONSTRAINT fk_report_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE TABLE ds.safety_event (
        event_id uuid NOT NULL,
        project_id uuid NOT NULL,
        dam_id uuid NOT NULL,
        dedup_key text NOT NULL,
        source text NOT NULL,
        mechanism text NOT NULL,
        location text NOT NULL,
        point_id uuid,
        alarm_episode_id uuid,
        rule_id uuid,
        rule_revision integer,
        level_rank integer NOT NULL,
        level_code text,
        level_label text,
        status text NOT NULL,
        data_quality text NOT NULL,
        assessment text NOT NULL,
        condition_active boolean NOT NULL,
        title_vi text NOT NULL,
        message_vi text NOT NULL,
        action_vi text,
        responsible text,
        evidence jsonb NOT NULL,
        observed_at timestamp with time zone NOT NULL,
        created_at timestamp with time zone NOT NULL,
        updated_at timestamp with time zone NOT NULL,
        due_at timestamp with time zone,
        escalation_level integer NOT NULL,
        duplicate_of uuid,
        CONSTRAINT pk_safety_event PRIMARY KEY (event_id),
        CONSTRAINT ck_ds_event_source CHECK (source IN ('ALARM','ANALYSIS','FIELD','DATA_LOSS')),
        CONSTRAINT ck_ds_event_status CHECK (status IN ('NEW','ACKNOWLEDGED','INVESTIGATING','ACTION_PENDING','RESOLVED','CLOSED','REOPENED','DUPLICATE_LINKED','CANNOT_VERIFY')),
        CONSTRAINT fk_safety_event_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE TABLE ds.event_action (
        action_id uuid NOT NULL,
        event_id uuid NOT NULL,
        project_id uuid NOT NULL,
        idempotency_key text NOT NULL,
        action_type text NOT NULL,
        actor text NOT NULL,
        from_status text,
        to_status text,
        note text,
        data jsonb,
        at timestamp with time zone NOT NULL,
        CONSTRAINT pk_event_action PRIMARY KEY (action_id),
        CONSTRAINT fk_event_action_safety_event_event_id FOREIGN KEY (event_id) REFERENCES ds.safety_event (event_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE INDEX ix_analysis_run_dam_id_module_subject_calculated_at ON ds.analysis_run (dam_id, module, subject, calculated_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE UNIQUE INDEX ix_analysis_run_dam_id_module_subject_input_fingerprint_config ON ds.analysis_run (dam_id, module, subject, input_fingerprint, config_revision, algorithm_version);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE INDEX ix_analysis_run_project_id ON ds.analysis_run (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE INDEX ix_attachment_entry_id ON ds.attachment (entry_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE INDEX ix_attachment_event_id ON ds.attachment (event_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE INDEX ix_attachment_project_id ON ds.attachment (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE UNIQUE INDEX ix_dam_config_dam_id_revision ON ds.dam_config (dam_id, revision);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE INDEX ix_dam_config_project_id ON ds.dam_config (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE UNIQUE INDEX ux_dam_config_current ON ds.dam_config (dam_id) WHERE superseded_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE INDEX ix_event_action_event_id_at ON ds.event_action (event_id, at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE UNIQUE INDEX ix_event_action_idempotency_key ON ds.event_action (idempotency_key);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE INDEX ix_field_log_dam_id_at ON ds.field_log (dam_id, at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE INDEX ix_field_log_project_id ON ds.field_log (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE INDEX ix_notify_channel_project_id ON ds.notify_channel (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE INDEX ix_notify_delivery_event_id_at ON ds.notify_delivery (event_id, at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE UNIQUE INDEX ix_report_dam_id_scope_period_start_layer_version ON ds.report (dam_id, scope, period_start, layer, version);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE INDEX ix_report_project_id ON ds.report (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE INDEX ix_safety_event_alarm_episode_id ON ds.safety_event (alarm_episode_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE INDEX ix_safety_event_project_id_status_level_rank ON ds.safety_event (project_id, status, level_rank);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    CREATE UNIQUE INDEX ux_ds_event_open_dedup ON ds.safety_event (dedup_key) WHERE status NOT IN ('CLOSED','DUPLICATE_LINKED');
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    DO $do$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT USAGE ON SCHEMA ds TO aito_app;
        GRANT SELECT, INSERT, UPDATE ON ALL TABLES IN SCHEMA ds TO aito_app;
        GRANT DELETE ON ds.notify_channel TO aito_app;
      END IF;
    END $do$;
    CREATE OR REPLACE FUNCTION ds.chan_sua() RETURNS trigger LANGUAGE plpgsql AS $fn$
    BEGIN
      RAISE EXCEPTION 'Bảng % bất biến – không sửa / xóa (AitoDam Safety R08 §06)', TG_TABLE_NAME USING ERRCODE = 'insufficient_privilege';
    END $fn$;
    DROP TRIGGER IF EXISTS tg_bat_bien ON ds.analysis_run;
    CREATE TRIGGER tg_bat_bien BEFORE UPDATE OR DELETE ON ds.analysis_run FOR EACH ROW EXECUTE FUNCTION ds.chan_sua();
    DROP TRIGGER IF EXISTS tg_bat_bien ON ds.event_action;
    CREATE TRIGGER tg_bat_bien BEFORE UPDATE OR DELETE ON ds.event_action FOR EACH ROW EXECUTE FUNCTION ds.chan_sua();
    DROP TRIGGER IF EXISTS tg_bat_bien ON ds.report;
    CREATE TRIGGER tg_bat_bien BEFORE UPDATE OR DELETE ON ds.report FOR EACH ROW EXECUTE FUNCTION ds.chan_sua();CREATE OR REPLACE FUNCTION ops.xoa_vinh_vien(p_kind text, p_id uuid) RETURNS jsonb
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
    DECLARE
      v_backup jsonb := '{}'::jsonb;
      v_rows jsonb;
      r record;
    BEGIN
      IF p_kind NOT IN ('CUSTOMER','PROJECT','ACCOUNT','DATALOGGER','SENSOR','CHANNEL','WORK_ORDER','MAINTENANCE_PLAN','ANALYSIS_RUN') THEN
        RAISE EXCEPTION 'Loại không hợp lệ: %', p_kind USING ERRCODE = 'check_violation';
      END IF;
      SET LOCAL session_replication_role = replica;

      DROP TABLE IF EXISTS xvv_customer, xvv_project, xvv_account, xvv_logger, xvv_channel, xvv_station, xvv_point, xvv_meas, xvv_sensor,
        xvv_element, xvv_formula, xvv_rule, xvv_episode, xvv_run, xvv_case, xvv_wo, xvv_plan, xvv_source, xvv_batch, xvv_identity;
      CREATE TEMP TABLE xvv_customer(id uuid PRIMARY KEY) ON COMMIT DROP;  CREATE TEMP TABLE xvv_project(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_account(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_logger(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_channel(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_station(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_point(id uuid PRIMARY KEY) ON COMMIT DROP;     CREATE TEMP TABLE xvv_meas(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_sensor(id uuid PRIMARY KEY) ON COMMIT DROP;    CREATE TEMP TABLE xvv_element(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_formula(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_rule(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_episode(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_run(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_case(id uuid PRIMARY KEY) ON COMMIT DROP;      CREATE TEMP TABLE xvv_wo(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_plan(id uuid PRIMARY KEY) ON COMMIT DROP;      CREATE TEMP TABLE xvv_source(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_batch(id uuid PRIMARY KEY) ON COMMIT DROP;     CREATE TEMP TABLE xvv_identity(id uuid PRIMARY KEY) ON COMMIT DROP;

      -- ---------------------------------------------------------------- 1. tập đối tượng theo loại
      IF p_kind = 'CUSTOMER' THEN
        INSERT INTO xvv_customer VALUES (p_id);
        INSERT INTO xvv_project SELECT project_id FROM core.project WHERE customer_id = p_id;
        INSERT INTO xvv_account SELECT account_id FROM auth.account WHERE customer_id = p_id;
      ELSIF p_kind = 'PROJECT' THEN
        INSERT INTO xvv_project VALUES (p_id);
      ELSIF p_kind = 'ACCOUNT' THEN
        INSERT INTO xvv_account VALUES (p_id);
      ELSIF p_kind = 'SENSOR' THEN
        INSERT INTO xvv_point VALUES (p_id);
      ELSIF p_kind = 'DATALOGGER' THEN
        INSERT INTO xvv_logger VALUES (p_id);
        INSERT INTO xvv_channel SELECT channel_id FROM core.physical_channel WHERE datalogger_id = p_id;
        -- chuỗi thô chỉ từng nối vào kênh của datalogger này và không thuộc cảm biến nào (khai báo cũ / số đọc chưa lắp cảm biến)
        INSERT INTO xvv_meas SELECT DISTINCT m.measurement_id FROM core.source_mapping_version mv JOIN core.measurement m ON m.measurement_id = mv.measurement_id
          WHERE mv.channel_id IN (SELECT id FROM xvv_channel) AND m.point_id IS NULL
            AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.measurement_id = m.measurement_id AND o.channel_id NOT IN (SELECT id FROM xvv_channel))
          ON CONFLICT DO NOTHING;
      ELSIF p_kind = 'CHANNEL' THEN
        -- số đọc thô (không thuộc cảm biến) đã bị xóa khỏi kênh này và không từng nối kênh khác
        INSERT INTO xvv_meas SELECT DISTINCT m.measurement_id FROM core.source_mapping_version mv JOIN core.measurement m ON m.measurement_id = mv.measurement_id
          WHERE mv.channel_id = p_id AND m.point_id IS NULL AND m.deleted_at IS NOT NULL
            AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.measurement_id = m.measurement_id AND o.channel_id IS DISTINCT FROM p_id);
      ELSIF p_kind = 'WORK_ORDER' THEN
        INSERT INTO xvv_wo VALUES (p_id);
      ELSIF p_kind = 'MAINTENANCE_PLAN' THEN
        INSERT INTO xvv_plan VALUES (p_id);
        INSERT INTO xvv_wo SELECT work_order_id FROM mnt.work_order WHERE plan_id = p_id;
      ELSIF p_kind = 'ANALYSIS_RUN' THEN
        INSERT INTO xvv_run VALUES (p_id);
      END IF;

      -- ---------------------------------------------------------------- 2. bao đóng theo quan hệ
      INSERT INTO xvv_point SELECT point_id FROM core.monitoring_point WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_meas SELECT measurement_id FROM core.measurement WHERE project_id IN (SELECT id FROM xvv_project) OR point_id IN (SELECT id FROM xvv_point) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_station SELECT station_id FROM core.station WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_logger SELECT a.device_id FROM core.station_device_assignment a WHERE a.device_kind = 'DATALOGGER' AND a.station_id IN (SELECT id FROM xvv_station)
        AND NOT EXISTS (SELECT 1 FROM core.station_device_assignment o JOIN core.station s ON s.station_id = o.station_id
                        WHERE o.device_id = a.device_id AND s.project_id NOT IN (SELECT id FROM xvv_project)) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_channel SELECT channel_id FROM core.physical_channel WHERE datalogger_id IN (SELECT id FROM xvv_logger) ON CONFLICT DO NOTHING;
      -- serial cảm biến chỉ từng lắp tại các vị trí bị xóa
      INSERT INTO xvv_sensor SELECT DISTINCT i.sensor_id FROM core.installation_version i WHERE i.point_id IN (SELECT id FROM xvv_point)
        AND NOT EXISTS (SELECT 1 FROM core.installation_version o WHERE o.sensor_id = i.sensor_id AND o.point_id NOT IN (SELECT id FROM xvv_point)) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_element SELECT element_id FROM core.measurement_element WHERE sensor_id IN (SELECT id FROM xvv_sensor);
      INSERT INTO xvv_formula SELECT formula_id FROM eng.formula_version WHERE project_id IN (SELECT id FROM xvv_project) OR sensor_id IN (SELECT id FROM xvv_sensor)
        OR output_measurement_id IN (SELECT id FROM xvv_meas) OR frequency_measurement_id IN (SELECT id FROM xvv_meas) OR temperature_measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_rule SELECT rule_id FROM alm.threshold_rule WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_episode SELECT episode_id FROM alm.episode WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_run SELECT run_id FROM ana.analysis_run WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_case SELECT case_id FROM ana.anomaly_case WHERE run_id IN (SELECT id FROM xvv_run) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_plan SELECT plan_id FROM mnt.plan WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_wo SELECT work_order_id FROM mnt.work_order WHERE project_id IN (SELECT id FROM xvv_project) OR point_id IN (SELECT id FROM xvv_point)
        OR plan_id IN (SELECT id FROM xvv_plan) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_source SELECT DISTINCT signal_source_id FROM core.source_mapping_version
        WHERE measurement_id IN (SELECT id FROM xvv_meas) OR channel_id IN (SELECT id FROM xvv_channel) OR sensor_id IN (SELECT id FROM xvv_sensor);
      INSERT INTO xvv_source SELECT signal_source_id FROM core.signal_source WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_identity SELECT source_identity_id FROM core.source_identity WHERE project_id IN (SELECT id FROM xvv_project);
      INSERT INTO xvv_batch SELECT DISTINCT batch_id FROM ingest.sample_ledger WHERE measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_batch SELECT batch_id FROM ingest.batch_journal WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_account SELECT a.account_id FROM auth.account a WHERE a.customer_id IN (SELECT id FROM xvv_customer) ON CONFLICT DO NOTHING;

      -- ---------------------------------------------------------------- 3. sao lưu + xóa (con → cha)
      FOR r IN SELECT * FROM (VALUES
        -- 28/11: nền phân tích – dự báo (schema fc, FC_001)
        -- 30/11: AitoDam Safety (schema ds, DS_001)
        (-30, 'ds.attachment',            'project_id IN (SELECT id FROM xvv_project)'),
        (-29, 'ds.field_log',             'project_id IN (SELECT id FROM xvv_project)'),
        (-28, 'ds.report',                'project_id IN (SELECT id FROM xvv_project)'),
        (-27, 'ds.notify_delivery',       'project_id IN (SELECT id FROM xvv_project)'),
        (-26, 'ds.notify_channel',        'project_id IN (SELECT id FROM xvv_project)'),
        (-25, 'ds.event_action',          'project_id IN (SELECT id FROM xvv_project)'),
        (-24, 'ds.safety_event',          'project_id IN (SELECT id FROM xvv_project)'),
        (-23, 'ds.analysis_run',          'project_id IN (SELECT id FROM xvv_project)'),
        (-22, 'ds.dam_config',            'project_id IN (SELECT id FROM xvv_project)'),
        -- 29/11: phiếu hiệu chuẩn đã Check (CAL_001)
        (-21, 'eng.calibration_check',    'project_id IN (SELECT id FROM xvv_project)'),
        (-18, 'fc.point_attr',            'project_id IN (SELECT id FROM xvv_project) OR point_id IN (SELECT id FROM xvv_point)'),
        (-17, 'fc.forecast_run',          'project_id IN (SELECT id FROM xvv_project) OR model_id IN (SELECT model_id FROM fc.model_version WHERE measurement_id IN (SELECT id FROM xvv_meas))'),
        (-16, 'fc.model_version',         'project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas)'),
        (-15, 'fc.scenario',              'project_id IN (SELECT id FROM xvv_project)'),
        (-14, 'fc.job',                   'project_id IN (SELECT id FROM xvv_project)'),
        (-13, 'fc.series_role',           'project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas)'),
        (-12, 'fc.manual_correction',     'project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas)'),
        (-11, 'fc.survey_epoch',          'project_id IN (SELECT id FROM xvv_project)'),
        (-10, 'fc.load_event',            'project_id IN (SELECT id FROM xvv_project)'),
        (-9,  'fc.structure_profile',     'project_id IN (SELECT id FROM xvv_project)'),
        (-8,  'fc.manual_source',         'project_id IN (SELECT id FROM xvv_project)'),
        -- 25/11: truyền dữ liệu về cơ quan (xfer), gateway WECON, máy thu thập tự đăng ký của dự án bị xóa (máy tự đăng ký lại ở trạng thái chưa gán)
        (-7, 'xfer.log',                  'project_id IN (SELECT id FROM xvv_project) OR destination_id IN (SELECT destination_id FROM xfer.destination WHERE project_id IN (SELECT id FROM xvv_project))'),
        (-6, 'xfer.item',                 'measurement_id IN (SELECT id FROM xvv_meas) OR destination_id IN (SELECT destination_id FROM xfer.destination WHERE project_id IN (SELECT id FROM xvv_project))'),
        (-5, 'xfer.destination',          'project_id IN (SELECT id FROM xvv_project)'),
        (-4, 'ops.gateway_sequence',      'gateway_id IN (SELECT gateway_id FROM core.gateway WHERE project_id IN (SELECT id FROM xvv_project))'),
        (-3, 'core.gateway',              'project_id IN (SELECT id FROM xvv_project)'),
        (-2, 'ops.edge_machine',          'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (1,  'ana.anomaly_review',        'case_id IN (SELECT id FROM xvv_case)'),
        (2,  'ana.anomaly_case',          'case_id IN (SELECT id FROM xvv_case)'),
        (3,  'ana.analysis_run',          'run_id IN (SELECT id FROM xvv_run)'),
        (4,  'alm.read_receipt',          'episode_id IN (SELECT id FROM xvv_episode) OR account_id IN (SELECT id FROM xvv_account)'),
        (5,  'alm.notification',          'episode_id IN (SELECT id FROM xvv_episode) OR project_id IN (SELECT id FROM xvv_project)'),
        (6,  'alm.transition',            'episode_id IN (SELECT id FROM xvv_episode) OR rule_id IN (SELECT id FROM xvv_rule)'),
        (7,  'alm.episode',               'episode_id IN (SELECT id FROM xvv_episode)'),
        (8,  'alm.evaluation',            'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project) OR rule_id IN (SELECT id FROM xvv_rule)'),
        (9,  'alm.measurement_state',     'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project)'),
        (10, 'alm.threshold_rule',        'rule_id IN (SELECT id FROM xvv_rule)'),
        (11, 'eng.calculation_run',       'formula_id IN (SELECT id FROM xvv_formula) OR project_id IN (SELECT id FROM xvv_project)'),
        (12, 'eng.formula_watermark',     'formula_id IN (SELECT id FROM xvv_formula)'),
        (13, 'eng.formula_version',       'formula_id IN (SELECT id FROM xvv_formula)'),
        (14, 'eng.baseline_version',      'measurement_id IN (SELECT id FROM xvv_meas)'),
        (15, 'eng.calibration_version',   'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (16, 'eng.zero_reading',          'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (17, 'geo.depth_position',        'point_id IN (SELECT id FROM xvv_point) OR sensor_id IN (SELECT id FROM xvv_sensor) OR project_id IN (SELECT id FROM xvv_project)'),
        (18, 'geo.geometry_version',      'object_id IN (SELECT id FROM xvv_point) OR object_id IN (SELECT id FROM xvv_station) OR project_id IN (SELECT id FROM xvv_project)'),
        (19, 'geo.import_batch',          'project_id IN (SELECT id FROM xvv_project)'),
        (20, 'mnt.evidence',              'work_order_id IN (SELECT id FROM xvv_wo) OR project_id IN (SELECT id FROM xvv_project)'),
        (21, 'mnt.work_order',            'work_order_id IN (SELECT id FROM xvv_wo)'),
        (22, 'mnt.plan',                  'plan_id IN (SELECT id FROM xvv_plan)'),
        (23, 'ingest.sample_conflict',    'measurement_id IN (SELECT id FROM xvv_meas)'),
        (24, 'ingest.sample_ledger',      'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project)'),
        (25, 'ingest.outbox',             'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (26, 'ingest.sample_conflict',    'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (27, 'ingest.batch_journal',      'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (28, 'ingest.raw_artifact',       'project_id IN (SELECT id FROM xvv_project)'),
        (29, 'ingest.unregistered_device','project_id IN (SELECT id FROM xvv_project)'),
        (30, 'core.source_mapping_version','measurement_id IN (SELECT id FROM xvv_meas) OR channel_id IN (SELECT id FROM xvv_channel) OR sensor_id IN (SELECT id FROM xvv_sensor)'),
        (31, 'core.signal_source',        'signal_source_id IN (SELECT id FROM xvv_source) AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.signal_source_id = t.signal_source_id)'),
        (32, 'core.installation_version', 'point_id IN (SELECT id FROM xvv_point) OR sensor_id IN (SELECT id FROM xvv_sensor)'),
        (33, 'core.measurement_element',  'element_id IN (SELECT id FROM xvv_element)'),
        (34, 'core.physical_sensor',      'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (35, 'core.measurement',          'measurement_id IN (SELECT id FROM xvv_meas)'),
        (36, 'core.monitoring_point',     'point_id IN (SELECT id FROM xvv_point)'),
        (37, 'ops.collector_health',      'project_id IN (SELECT id FROM xvv_project)'),
        (38, 'ops.edge_diagnostic',       'project_id IN (SELECT id FROM xvv_project)'),
        (39, 'core.collector',            'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (40, 'core.source_identity',      'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (41, 'core.station_device_assignment', 'device_id IN (SELECT id FROM xvv_logger) OR station_id IN (SELECT id FROM xvv_station)'),
        (42, 'core.physical_channel',     'channel_id IN (SELECT id FROM xvv_channel)'),
        (43, 'core.datalogger',           'datalogger_id IN (SELECT id FROM xvv_logger)'),
        (44, 'core.station',              'station_id IN (SELECT id FROM xvv_station)'),
        (45, 'auth.project_grant',        'account_id IN (SELECT id FROM xvv_account) OR project_id IN (SELECT id FROM xvv_project)'),
        (46, 'auth.account',              'account_id IN (SELECT id FROM xvv_account)'),
        (47, 'core.project',              'project_id IN (SELECT id FROM xvv_project)'),
        (48, 'core.customer',             'customer_id IN (SELECT id FROM xvv_customer)')
      ) AS x(n, bang, dk) ORDER BY n
      LOOP
        EXECUTE format('SELECT coalesce(jsonb_agg(to_jsonb(t)), ''[]''::jsonb) FROM %s t WHERE %s', r.bang, r.dk) INTO v_rows;
        IF jsonb_array_length(v_rows) > 0 THEN
          EXECUTE format('DELETE FROM %s t WHERE %s', r.bang, r.dk);
          v_backup := jsonb_set(v_backup, ARRAY[r.bang], coalesce(v_backup -> r.bang, '[]'::jsonb) || v_rows);
        END IF;
      END LOOP;

      RETURN jsonb_build_object('kind', p_kind, 'id', p_id, 'at', now(), 'tables', v_backup,
        'measurements', (SELECT coalesce(jsonb_agg(id), '[]'::jsonb) FROM xvv_meas),
        'projects', (SELECT coalesce(jsonb_agg(id), '[]'::jsonb) FROM xvv_project));
    END $fn$;
    DO $do$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT EXECUTE ON FUNCTION ops.xoa_vinh_vien(text, uuid) TO aito_app;
      END IF;
    END $do$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130003540_DS_001_AnToanDap') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261130003540_DS_001_AnToanDap', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'cam') THEN
            CREATE SCHEMA cam;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE TABLE cam.audit (
        audit_id uuid NOT NULL,
        project_id uuid NOT NULL,
        camera_id uuid,
        actor text NOT NULL,
        action text NOT NULL,
        result text NOT NULL,
        detail jsonb,
        at timestamp with time zone NOT NULL,
        CONSTRAINT pk_audit PRIMARY KEY (audit_id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE TABLE cam.camera (
        camera_id uuid NOT NULL,
        project_id uuid NOT NULL,
        display_name text NOT NULL,
        brand text NOT NULL,
        model text,
        firmware text,
        serial_hash text,
        device_kind text NOT NULL,
        location_point_id uuid,
        latitude double precision,
        longitude double precision,
        capabilities jsonb NOT NULL,
        status text NOT NULL,
        last_error text,
        verified_at timestamp with time zone,
        verified_by text,
        last_frame_at timestamp with time zone,
        created_at timestamp with time zone NOT NULL,
        updated_at timestamp with time zone NOT NULL,
        created_by text NOT NULL,
        CONSTRAINT pk_camera PRIMARY KEY (camera_id),
        CONSTRAINT ck_cam_brand CHECK (brand IN ('HIKVISION','DAHUA','KBVISION','IMOU','ONVIF')),
        CONSTRAINT ck_cam_kind CHECK (device_kind IN ('IP','NVR_CHANNEL','CLOUD')),
        CONSTRAINT ck_cam_status CHECK (status IN ('DISCOVERING','FOUND','AUTH_REQUIRED','TESTING','VERIFIED','UNVERIFIED','OFFLINE','UNSUPPORTED')),
        CONSTRAINT fk_camera_monitoring_point_location_point_id FOREIGN KEY (location_point_id) REFERENCES core.monitoring_point (point_id) ON DELETE SET NULL,
        CONSTRAINT fk_camera_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE TABLE cam.cloud_account (
        account_id uuid NOT NULL,
        project_id uuid NOT NULL,
        provider text NOT NULL,
        app_id text NOT NULL,
        secret_protected bytea NOT NULL,
        endpoint text,
        created_at timestamp with time zone NOT NULL,
        created_by text NOT NULL,
        CONSTRAINT pk_cloud_account PRIMARY KEY (account_id),
        CONSTRAINT ck_cam_cloud_provider CHECK (provider IN ('IMOU')),
        CONSTRAINT fk_cloud_account_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE TABLE cam.connection_test (
        test_id uuid NOT NULL,
        project_id uuid NOT NULL,
        machine_id uuid,
        status text NOT NULL,
        error_code text,
        result jsonb NOT NULL,
        credential_protected bytea,
        frame_confirmed_at timestamp with time zone,
        created_by text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        expires_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_connection_test PRIMARY KEY (test_id),
        CONSTRAINT fk_connection_test_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE TABLE cam.discovery_session (
        session_id uuid NOT NULL,
        project_id uuid NOT NULL,
        machine_id uuid NOT NULL,
        initiated_by text NOT NULL,
        started_at timestamp with time zone NOT NULL,
        expires_at timestamp with time zone NOT NULL,
        status text NOT NULL,
        error_code text,
        networks jsonb,
        candidates jsonb,
        CONSTRAINT pk_discovery_session PRIMARY KEY (session_id),
        CONSTRAINT ck_cam_disc_status CHECK (status IN ('DISCOVERING','DONE','FAILED')),
        CONSTRAINT fk_discovery_session_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE TABLE cam.connection (
        connection_id uuid NOT NULL,
        camera_id uuid NOT NULL,
        transport_kind text NOT NULL,
        source_kind text NOT NULL,
        machine_id uuid,
        protocol text NOT NULL,
        host text,
        onvif_port integer NOT NULL,
        rtsp_port integer NOT NULL,
        onvif_path text,
        profile_main text,
        profile_sub text,
        rtsp_main_path text,
        rtsp_sub_path text,
        channel_number integer,
        cloud_device_id text,
        credential_protected bytea,
        last_success_at timestamp with time zone,
        fail_count integer NOT NULL,
        next_check_at timestamp with time zone,
        CONSTRAINT pk_connection PRIMARY KEY (connection_id),
        CONSTRAINT ck_cam_protocol CHECK (protocol IN ('ONVIF','RTSP','CLOUD')),
        CONSTRAINT ck_cam_source CHECK (source_kind IN ('DIRECT','NVR','CLOUD')),
        CONSTRAINT ck_cam_transport CHECK (transport_kind IN ('FIXED_INTERNET','FIBER','CELLULAR','LAN','CLOUD')),
        CONSTRAINT fk_connection_camera_camera_id FOREIGN KEY (camera_id) REFERENCES cam.camera (camera_id) ON DELETE CASCADE,
        CONSTRAINT fk_connection_edge_machine_machine_id FOREIGN KEY (machine_id) REFERENCES ops.edge_machine (machine_id) ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE TABLE cam.event_link (
        link_id uuid NOT NULL,
        project_id uuid NOT NULL,
        camera_id uuid NOT NULL,
        episode_id uuid NOT NULL,
        event_time timestamp with time zone NOT NULL,
        status text NOT NULL,
        error_code text,
        snapshot bytea,
        snapshot_type text,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_event_link PRIMARY KEY (link_id),
        CONSTRAINT ck_cam_evt_status CHECK (status IN ('OK','FAILED')),
        CONSTRAINT fk_event_link_camera_camera_id FOREIGN KEY (camera_id) REFERENCES cam.camera (camera_id) ON DELETE CASCADE,
        CONSTRAINT fk_event_link_episode_episode_id FOREIGN KEY (episode_id) REFERENCES alm.episode (episode_id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE TABLE cam.sensor_link (
        camera_id uuid NOT NULL,
        point_id uuid NOT NULL,
        relation_kind text NOT NULL,
        created_at timestamp with time zone NOT NULL,
        created_by text NOT NULL,
        CONSTRAINT pk_sensor_link PRIMARY KEY (camera_id, point_id),
        CONSTRAINT ck_cam_rel CHECK (relation_kind IN ('VIEW_OF','NEARBY')),
        CONSTRAINT fk_sensor_link_camera_camera_id FOREIGN KEY (camera_id) REFERENCES cam.camera (camera_id) ON DELETE CASCADE,
        CONSTRAINT fk_sensor_link_monitoring_point_point_id FOREIGN KEY (point_id) REFERENCES core.monitoring_point (point_id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE INDEX ix_audit_project_id_at ON cam.audit (project_id, at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE INDEX ix_camera_location_point_id ON cam.camera (location_point_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE INDEX ix_camera_project_id ON cam.camera (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE UNIQUE INDEX ux_cam_serial ON cam.camera (project_id, serial_hash) WHERE serial_hash IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE UNIQUE INDEX ix_cloud_account_project_id_provider ON cam.cloud_account (project_id, provider);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE UNIQUE INDEX ix_connection_camera_id ON cam.connection (camera_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE INDEX ix_connection_machine_id_host_channel_number ON cam.connection (machine_id, host, channel_number);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE INDEX ix_connection_test_expires_at ON cam.connection_test (expires_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE INDEX ix_connection_test_project_id ON cam.connection_test (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE INDEX ix_discovery_session_expires_at ON cam.discovery_session (expires_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE INDEX ix_discovery_session_project_id ON cam.discovery_session (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE UNIQUE INDEX ix_event_link_camera_id_episode_id ON cam.event_link (camera_id, episode_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE INDEX ix_event_link_episode_id ON cam.event_link (episode_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE INDEX ix_sensor_link_point_id ON cam.sensor_link (point_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    DO $do$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT USAGE ON SCHEMA cam TO aito_app;
        GRANT SELECT, INSERT, UPDATE ON ALL TABLES IN SCHEMA cam TO aito_app;
        GRANT DELETE ON cam.sensor_link, cam.discovery_session, cam.connection_test, cam.connection, cam.camera, cam.cloud_account TO aito_app;
      END IF;
    END $do$;
    -- nhật ký thao tác camera: chỉ thêm, không sửa / xóa (trừ ops.xoa_vinh_vien)
    CREATE OR REPLACE FUNCTION cam.chan_sua() RETURNS trigger LANGUAGE plpgsql AS $f$
    BEGIN
      IF current_setting('session_replication_role', true) = 'replica' THEN RETURN COALESCE(NEW, OLD); END IF;
      RAISE EXCEPTION 'Nhật ký camera là bất biến' USING ERRCODE = 'insufficient_privilege';
    END $f$;
    DROP TRIGGER IF EXISTS tr_cam_audit_bat_bien ON cam.audit;
    CREATE TRIGGER tr_cam_audit_bat_bien BEFORE UPDATE OR DELETE ON cam.audit FOR EACH ROW EXECUTE FUNCTION cam.chan_sua();
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    CREATE OR REPLACE FUNCTION ops.xoa_vinh_vien(p_kind text, p_id uuid) RETURNS jsonb
    LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
    DECLARE
      v_backup jsonb := '{}'::jsonb;
      v_rows jsonb;
      r record;
    BEGIN
      IF p_kind NOT IN ('CUSTOMER','PROJECT','ACCOUNT','DATALOGGER','SENSOR','CHANNEL','WORK_ORDER','MAINTENANCE_PLAN','ANALYSIS_RUN') THEN
        RAISE EXCEPTION 'Loại không hợp lệ: %', p_kind USING ERRCODE = 'check_violation';
      END IF;
      SET LOCAL session_replication_role = replica;

      DROP TABLE IF EXISTS xvv_customer, xvv_project, xvv_account, xvv_logger, xvv_channel, xvv_station, xvv_point, xvv_meas, xvv_sensor,
        xvv_element, xvv_formula, xvv_rule, xvv_episode, xvv_run, xvv_case, xvv_wo, xvv_plan, xvv_source, xvv_batch, xvv_identity;
      CREATE TEMP TABLE xvv_customer(id uuid PRIMARY KEY) ON COMMIT DROP;  CREATE TEMP TABLE xvv_project(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_account(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_logger(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_channel(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_station(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_point(id uuid PRIMARY KEY) ON COMMIT DROP;     CREATE TEMP TABLE xvv_meas(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_sensor(id uuid PRIMARY KEY) ON COMMIT DROP;    CREATE TEMP TABLE xvv_element(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_formula(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_rule(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_episode(id uuid PRIMARY KEY) ON COMMIT DROP;   CREATE TEMP TABLE xvv_run(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_case(id uuid PRIMARY KEY) ON COMMIT DROP;      CREATE TEMP TABLE xvv_wo(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_plan(id uuid PRIMARY KEY) ON COMMIT DROP;      CREATE TEMP TABLE xvv_source(id uuid PRIMARY KEY) ON COMMIT DROP;
      CREATE TEMP TABLE xvv_batch(id uuid PRIMARY KEY) ON COMMIT DROP;     CREATE TEMP TABLE xvv_identity(id uuid PRIMARY KEY) ON COMMIT DROP;

      -- ---------------------------------------------------------------- 1. tập đối tượng theo loại
      IF p_kind = 'CUSTOMER' THEN
        INSERT INTO xvv_customer VALUES (p_id);
        INSERT INTO xvv_project SELECT project_id FROM core.project WHERE customer_id = p_id;
        INSERT INTO xvv_account SELECT account_id FROM auth.account WHERE customer_id = p_id;
      ELSIF p_kind = 'PROJECT' THEN
        INSERT INTO xvv_project VALUES (p_id);
      ELSIF p_kind = 'ACCOUNT' THEN
        INSERT INTO xvv_account VALUES (p_id);
      ELSIF p_kind = 'SENSOR' THEN
        INSERT INTO xvv_point VALUES (p_id);
      ELSIF p_kind = 'DATALOGGER' THEN
        INSERT INTO xvv_logger VALUES (p_id);
        INSERT INTO xvv_channel SELECT channel_id FROM core.physical_channel WHERE datalogger_id = p_id;
        -- chuỗi thô chỉ từng nối vào kênh của datalogger này và không thuộc cảm biến nào (khai báo cũ / số đọc chưa lắp cảm biến)
        INSERT INTO xvv_meas SELECT DISTINCT m.measurement_id FROM core.source_mapping_version mv JOIN core.measurement m ON m.measurement_id = mv.measurement_id
          WHERE mv.channel_id IN (SELECT id FROM xvv_channel) AND m.point_id IS NULL
            AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.measurement_id = m.measurement_id AND o.channel_id NOT IN (SELECT id FROM xvv_channel))
          ON CONFLICT DO NOTHING;
      ELSIF p_kind = 'CHANNEL' THEN
        -- số đọc thô (không thuộc cảm biến) đã bị xóa khỏi kênh này và không từng nối kênh khác
        INSERT INTO xvv_meas SELECT DISTINCT m.measurement_id FROM core.source_mapping_version mv JOIN core.measurement m ON m.measurement_id = mv.measurement_id
          WHERE mv.channel_id = p_id AND m.point_id IS NULL AND m.deleted_at IS NOT NULL
            AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.measurement_id = m.measurement_id AND o.channel_id IS DISTINCT FROM p_id);
      ELSIF p_kind = 'WORK_ORDER' THEN
        INSERT INTO xvv_wo VALUES (p_id);
      ELSIF p_kind = 'MAINTENANCE_PLAN' THEN
        INSERT INTO xvv_plan VALUES (p_id);
        INSERT INTO xvv_wo SELECT work_order_id FROM mnt.work_order WHERE plan_id = p_id;
      ELSIF p_kind = 'ANALYSIS_RUN' THEN
        INSERT INTO xvv_run VALUES (p_id);
      END IF;

      -- ---------------------------------------------------------------- 2. bao đóng theo quan hệ
      INSERT INTO xvv_point SELECT point_id FROM core.monitoring_point WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_meas SELECT measurement_id FROM core.measurement WHERE project_id IN (SELECT id FROM xvv_project) OR point_id IN (SELECT id FROM xvv_point) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_station SELECT station_id FROM core.station WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_logger SELECT a.device_id FROM core.station_device_assignment a WHERE a.device_kind = 'DATALOGGER' AND a.station_id IN (SELECT id FROM xvv_station)
        AND NOT EXISTS (SELECT 1 FROM core.station_device_assignment o JOIN core.station s ON s.station_id = o.station_id
                        WHERE o.device_id = a.device_id AND s.project_id NOT IN (SELECT id FROM xvv_project)) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_channel SELECT channel_id FROM core.physical_channel WHERE datalogger_id IN (SELECT id FROM xvv_logger) ON CONFLICT DO NOTHING;
      -- serial cảm biến chỉ từng lắp tại các vị trí bị xóa
      INSERT INTO xvv_sensor SELECT DISTINCT i.sensor_id FROM core.installation_version i WHERE i.point_id IN (SELECT id FROM xvv_point)
        AND NOT EXISTS (SELECT 1 FROM core.installation_version o WHERE o.sensor_id = i.sensor_id AND o.point_id NOT IN (SELECT id FROM xvv_point)) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_element SELECT element_id FROM core.measurement_element WHERE sensor_id IN (SELECT id FROM xvv_sensor);
      INSERT INTO xvv_formula SELECT formula_id FROM eng.formula_version WHERE project_id IN (SELECT id FROM xvv_project) OR sensor_id IN (SELECT id FROM xvv_sensor)
        OR output_measurement_id IN (SELECT id FROM xvv_meas) OR frequency_measurement_id IN (SELECT id FROM xvv_meas) OR temperature_measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_rule SELECT rule_id FROM alm.threshold_rule WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_episode SELECT episode_id FROM alm.episode WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_run SELECT run_id FROM ana.analysis_run WHERE project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_case SELECT case_id FROM ana.anomaly_case WHERE run_id IN (SELECT id FROM xvv_run) OR measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_plan SELECT plan_id FROM mnt.plan WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_wo SELECT work_order_id FROM mnt.work_order WHERE project_id IN (SELECT id FROM xvv_project) OR point_id IN (SELECT id FROM xvv_point)
        OR plan_id IN (SELECT id FROM xvv_plan) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_source SELECT DISTINCT signal_source_id FROM core.source_mapping_version
        WHERE measurement_id IN (SELECT id FROM xvv_meas) OR channel_id IN (SELECT id FROM xvv_channel) OR sensor_id IN (SELECT id FROM xvv_sensor);
      INSERT INTO xvv_source SELECT signal_source_id FROM core.signal_source WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_identity SELECT source_identity_id FROM core.source_identity WHERE project_id IN (SELECT id FROM xvv_project);
      INSERT INTO xvv_batch SELECT DISTINCT batch_id FROM ingest.sample_ledger WHERE measurement_id IN (SELECT id FROM xvv_meas);
      INSERT INTO xvv_batch SELECT batch_id FROM ingest.batch_journal WHERE project_id IN (SELECT id FROM xvv_project) ON CONFLICT DO NOTHING;
      INSERT INTO xvv_account SELECT a.account_id FROM auth.account a WHERE a.customer_id IN (SELECT id FROM xvv_customer) ON CONFLICT DO NOTHING;

      -- ---------------------------------------------------------------- 3. sao lưu + xóa (con → cha)
      FOR r IN SELECT * FROM (VALUES
        -- 28/11: nền phân tích – dự báo (schema fc, FC_001)
        -- 30/11: AitoCamera R04 (schema cam, CAM_001)
        (-40, 'cam.event_link',           'project_id IN (SELECT id FROM xvv_project) OR episode_id IN (SELECT id FROM xvv_episode) OR camera_id IN (SELECT camera_id FROM cam.camera WHERE project_id IN (SELECT id FROM xvv_project))'),
        (-39, 'cam.sensor_link',          'point_id IN (SELECT id FROM xvv_point) OR camera_id IN (SELECT camera_id FROM cam.camera WHERE project_id IN (SELECT id FROM xvv_project))'),
        (-38, 'cam.connection',           'camera_id IN (SELECT camera_id FROM cam.camera WHERE project_id IN (SELECT id FROM xvv_project))'),
        (-37, 'cam.audit',                'project_id IN (SELECT id FROM xvv_project)'),
        (-36, 'cam.connection_test',      'project_id IN (SELECT id FROM xvv_project)'),
        (-35, 'cam.discovery_session',    'project_id IN (SELECT id FROM xvv_project)'),
        (-34, 'cam.cloud_account',        'project_id IN (SELECT id FROM xvv_project)'),
        (-33, 'cam.camera',               'project_id IN (SELECT id FROM xvv_project)'),
        -- 30/11: AitoDam Safety (schema ds, DS_001)
        (-30, 'ds.attachment',            'project_id IN (SELECT id FROM xvv_project)'),
        (-29, 'ds.field_log',             'project_id IN (SELECT id FROM xvv_project)'),
        (-28, 'ds.report',                'project_id IN (SELECT id FROM xvv_project)'),
        (-27, 'ds.notify_delivery',       'project_id IN (SELECT id FROM xvv_project)'),
        (-26, 'ds.notify_channel',        'project_id IN (SELECT id FROM xvv_project)'),
        (-25, 'ds.event_action',          'project_id IN (SELECT id FROM xvv_project)'),
        (-24, 'ds.safety_event',          'project_id IN (SELECT id FROM xvv_project)'),
        (-23, 'ds.analysis_run',          'project_id IN (SELECT id FROM xvv_project)'),
        (-22, 'ds.dam_config',            'project_id IN (SELECT id FROM xvv_project)'),
        -- 29/11: phiếu hiệu chuẩn đã Check (CAL_001)
        (-21, 'eng.calibration_check',    'project_id IN (SELECT id FROM xvv_project)'),
        (-18, 'fc.point_attr',            'project_id IN (SELECT id FROM xvv_project) OR point_id IN (SELECT id FROM xvv_point)'),
        (-17, 'fc.forecast_run',          'project_id IN (SELECT id FROM xvv_project) OR model_id IN (SELECT model_id FROM fc.model_version WHERE measurement_id IN (SELECT id FROM xvv_meas))'),
        (-16, 'fc.model_version',         'project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas)'),
        (-15, 'fc.scenario',              'project_id IN (SELECT id FROM xvv_project)'),
        (-14, 'fc.job',                   'project_id IN (SELECT id FROM xvv_project)'),
        (-13, 'fc.series_role',           'project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas)'),
        (-12, 'fc.manual_correction',     'project_id IN (SELECT id FROM xvv_project) OR measurement_id IN (SELECT id FROM xvv_meas)'),
        (-11, 'fc.survey_epoch',          'project_id IN (SELECT id FROM xvv_project)'),
        (-10, 'fc.load_event',            'project_id IN (SELECT id FROM xvv_project)'),
        (-9,  'fc.structure_profile',     'project_id IN (SELECT id FROM xvv_project)'),
        (-8,  'fc.manual_source',         'project_id IN (SELECT id FROM xvv_project)'),
        -- 25/11: truyền dữ liệu về cơ quan (xfer), gateway WECON, máy thu thập tự đăng ký của dự án bị xóa (máy tự đăng ký lại ở trạng thái chưa gán)
        (-7, 'xfer.log',                  'project_id IN (SELECT id FROM xvv_project) OR destination_id IN (SELECT destination_id FROM xfer.destination WHERE project_id IN (SELECT id FROM xvv_project))'),
        (-6, 'xfer.item',                 'measurement_id IN (SELECT id FROM xvv_meas) OR destination_id IN (SELECT destination_id FROM xfer.destination WHERE project_id IN (SELECT id FROM xvv_project))'),
        (-5, 'xfer.destination',          'project_id IN (SELECT id FROM xvv_project)'),
        (-4, 'ops.gateway_sequence',      'gateway_id IN (SELECT gateway_id FROM core.gateway WHERE project_id IN (SELECT id FROM xvv_project))'),
        (-3, 'core.gateway',              'project_id IN (SELECT id FROM xvv_project)'),
        (-2, 'ops.edge_machine',          'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (1,  'ana.anomaly_review',        'case_id IN (SELECT id FROM xvv_case)'),
        (2,  'ana.anomaly_case',          'case_id IN (SELECT id FROM xvv_case)'),
        (3,  'ana.analysis_run',          'run_id IN (SELECT id FROM xvv_run)'),
        (4,  'alm.read_receipt',          'episode_id IN (SELECT id FROM xvv_episode) OR account_id IN (SELECT id FROM xvv_account)'),
        (5,  'alm.notification',          'episode_id IN (SELECT id FROM xvv_episode) OR project_id IN (SELECT id FROM xvv_project)'),
        (6,  'alm.transition',            'episode_id IN (SELECT id FROM xvv_episode) OR rule_id IN (SELECT id FROM xvv_rule)'),
        (7,  'alm.episode',               'episode_id IN (SELECT id FROM xvv_episode)'),
        (8,  'alm.evaluation',            'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project) OR rule_id IN (SELECT id FROM xvv_rule)'),
        (9,  'alm.measurement_state',     'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project)'),
        (10, 'alm.threshold_rule',        'rule_id IN (SELECT id FROM xvv_rule)'),
        (11, 'eng.calculation_run',       'formula_id IN (SELECT id FROM xvv_formula) OR project_id IN (SELECT id FROM xvv_project)'),
        (12, 'eng.formula_watermark',     'formula_id IN (SELECT id FROM xvv_formula)'),
        (13, 'eng.formula_version',       'formula_id IN (SELECT id FROM xvv_formula)'),
        (14, 'eng.baseline_version',      'measurement_id IN (SELECT id FROM xvv_meas)'),
        (15, 'eng.calibration_version',   'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (16, 'eng.zero_reading',          'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (17, 'geo.depth_position',        'point_id IN (SELECT id FROM xvv_point) OR sensor_id IN (SELECT id FROM xvv_sensor) OR project_id IN (SELECT id FROM xvv_project)'),
        (18, 'geo.geometry_version',      'object_id IN (SELECT id FROM xvv_point) OR object_id IN (SELECT id FROM xvv_station) OR project_id IN (SELECT id FROM xvv_project)'),
        (19, 'geo.import_batch',          'project_id IN (SELECT id FROM xvv_project)'),
        (20, 'mnt.evidence',              'work_order_id IN (SELECT id FROM xvv_wo) OR project_id IN (SELECT id FROM xvv_project)'),
        (21, 'mnt.work_order',            'work_order_id IN (SELECT id FROM xvv_wo)'),
        (22, 'mnt.plan',                  'plan_id IN (SELECT id FROM xvv_plan)'),
        (23, 'ingest.sample_conflict',    'measurement_id IN (SELECT id FROM xvv_meas)'),
        (24, 'ingest.sample_ledger',      'measurement_id IN (SELECT id FROM xvv_meas) OR project_id IN (SELECT id FROM xvv_project)'),
        (25, 'ingest.outbox',             'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (26, 'ingest.sample_conflict',    'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (27, 'ingest.batch_journal',      'batch_id IN (SELECT id FROM xvv_batch) AND NOT EXISTS (SELECT 1 FROM ingest.sample_ledger l WHERE l.batch_id = t.batch_id)'),
        (28, 'ingest.raw_artifact',       'project_id IN (SELECT id FROM xvv_project)'),
        (29, 'ingest.unregistered_device','project_id IN (SELECT id FROM xvv_project)'),
        (30, 'core.source_mapping_version','measurement_id IN (SELECT id FROM xvv_meas) OR channel_id IN (SELECT id FROM xvv_channel) OR sensor_id IN (SELECT id FROM xvv_sensor)'),
        (31, 'core.signal_source',        'signal_source_id IN (SELECT id FROM xvv_source) AND NOT EXISTS (SELECT 1 FROM core.source_mapping_version o WHERE o.signal_source_id = t.signal_source_id)'),
        (32, 'core.installation_version', 'point_id IN (SELECT id FROM xvv_point) OR sensor_id IN (SELECT id FROM xvv_sensor)'),
        (33, 'core.measurement_element',  'element_id IN (SELECT id FROM xvv_element)'),
        (34, 'core.physical_sensor',      'sensor_id IN (SELECT id FROM xvv_sensor)'),
        (35, 'core.measurement',          'measurement_id IN (SELECT id FROM xvv_meas)'),
        (36, 'core.monitoring_point',     'point_id IN (SELECT id FROM xvv_point)'),
        (37, 'ops.collector_health',      'project_id IN (SELECT id FROM xvv_project)'),
        (38, 'ops.edge_diagnostic',       'project_id IN (SELECT id FROM xvv_project)'),
        (39, 'core.collector',            'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (40, 'core.source_identity',      'source_identity_id IN (SELECT id FROM xvv_identity)'),
        (41, 'core.station_device_assignment', 'device_id IN (SELECT id FROM xvv_logger) OR station_id IN (SELECT id FROM xvv_station)'),
        (42, 'core.physical_channel',     'channel_id IN (SELECT id FROM xvv_channel)'),
        (43, 'core.datalogger',           'datalogger_id IN (SELECT id FROM xvv_logger)'),
        (44, 'core.station',              'station_id IN (SELECT id FROM xvv_station)'),
        (45, 'auth.project_grant',        'account_id IN (SELECT id FROM xvv_account) OR project_id IN (SELECT id FROM xvv_project)'),
        (46, 'auth.account',              'account_id IN (SELECT id FROM xvv_account)'),
        (47, 'core.project',              'project_id IN (SELECT id FROM xvv_project)'),
        (48, 'core.customer',             'customer_id IN (SELECT id FROM xvv_customer)')
      ) AS x(n, bang, dk) ORDER BY n
      LOOP
        EXECUTE format('SELECT coalesce(jsonb_agg(to_jsonb(t)), ''[]''::jsonb) FROM %s t WHERE %s', r.bang, r.dk) INTO v_rows;
        IF jsonb_array_length(v_rows) > 0 THEN
          EXECUTE format('DELETE FROM %s t WHERE %s', r.bang, r.dk);
          v_backup := jsonb_set(v_backup, ARRAY[r.bang], coalesce(v_backup -> r.bang, '[]'::jsonb) || v_rows);
        END IF;
      END LOOP;

      -- camera còn lại (dự án khác) đặt vị trí theo điểm đo vừa bị xóa → bỏ tham chiếu (camera không bị xóa theo cảm biến – SRS-DEV-04)
      UPDATE cam.camera SET location_point_id = NULL WHERE location_point_id IN (SELECT id FROM xvv_point);

      RETURN jsonb_build_object('kind', p_kind, 'id', p_id, 'at', now(), 'tables', v_backup,
        'measurements', (SELECT coalesce(jsonb_agg(id), '[]'::jsonb) FROM xvv_meas),
        'projects', (SELECT coalesce(jsonb_agg(id), '[]'::jsonb) FROM xvv_project));
    END $fn$;
    DO $do$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT EXECUTE ON FUNCTION ops.xoa_vinh_vien(text, uuid) TO aito_app;
      END IF;
    END $do$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261130050934_CAM_001_Camera') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261130050934_CAM_001_Camera', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261204101454_PERF_001_ChiMucSoMauTheoPhepDo') THEN
    CREATE INDEX ix_sample_ledger_measurement ON ingest.sample_ledger (measurement_id, status, measured_at) INCLUDE (server_received_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261204101454_PERF_001_ChiMucSoMauTheoPhepDo') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261204101454_PERF_001_ChiMucSoMauTheoPhepDo', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261215003454_LV_001_GiaTriHienThoi') THEN
    CREATE TABLE core.latest_value (
        measurement_id uuid NOT NULL,
        project_id uuid NOT NULL,
        source character varying(8) NOT NULL,
        value double precision,
        text text,
        unit character varying(32),
        quality character varying(32),
        measured_at timestamp with time zone NOT NULL,
        updated_at timestamp with time zone NOT NULL,
        CONSTRAINT pk_latest_value PRIMARY KEY (measurement_id),
        CONSTRAINT ck_latest_value_source CHECK (source IN ('RAW','ENG')),
        CONSTRAINT fk_latest_value_measurements_measurement_id FOREIGN KEY (measurement_id) REFERENCES core.measurement (measurement_id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261215003454_LV_001_GiaTriHienThoi') THEN
    CREATE INDEX ix_latest_value_project_id ON core.latest_value (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261215003454_LV_001_GiaTriHienThoi') THEN
    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT SELECT, INSERT, UPDATE ON core.latest_value TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261215003454_LV_001_GiaTriHienThoi') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261215003454_LV_001_GiaTriHienThoi', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261215041709_DRW_001_BanVeNen') THEN
    CREATE TABLE geo.drawing (
        drawing_id uuid NOT NULL,
        project_id uuid NOT NULL,
        name character varying(120) NOT NULL,
        kind character varying(16) NOT NULL,
        file_name character varying(260) NOT NULL,
        sha256 character varying(64) NOT NULL,
        crs_id character varying(64),
        unit_to_metre double precision NOT NULL,
        min_x double precision NOT NULL,
        min_y double precision NOT NULL,
        max_x double precision NOT NULL,
        max_y double precision NOT NULL,
        item_count integer NOT NULL,
        source_type character varying(8) NOT NULL,
        image_mime character varying(32),
        georef jsonb,
        markup jsonb,
        vector bytea NOT NULL,
        created_at timestamp with time zone NOT NULL,
        created_by character varying(64) NOT NULL,
        deleted_at timestamp with time zone,
        CONSTRAINT pk_drawing PRIMARY KEY (drawing_id),
        CONSTRAINT ck_drawing_kind CHECK (kind IN ('PLAN','SECTION')),
        CONSTRAINT ck_drawing_source CHECK (source_type IN ('CAD','IMAGE')),
        CONSTRAINT fk_drawing_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261215041709_DRW_001_BanVeNen') THEN
    CREATE TABLE geo.drawing_placement (
        drawing_id uuid NOT NULL,
        point_id uuid NOT NULL,
        x double precision NOT NULL,
        y double precision NOT NULL,
        updated_at timestamp with time zone NOT NULL,
        updated_by character varying(64) NOT NULL,
        CONSTRAINT pk_drawing_placement PRIMARY KEY (drawing_id, point_id),
        CONSTRAINT fk_drawing_placement_drawing_drawing_id FOREIGN KEY (drawing_id) REFERENCES geo.drawing (drawing_id) ON DELETE CASCADE,
        CONSTRAINT fk_drawing_placement_monitoring_point_point_id FOREIGN KEY (point_id) REFERENCES core.monitoring_point (point_id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261215041709_DRW_001_BanVeNen') THEN
    CREATE INDEX ix_drawing_project_id ON geo.drawing (project_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261215041709_DRW_001_BanVeNen') THEN
    CREATE INDEX ix_drawing_placement_point_id ON geo.drawing_placement (point_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261215041709_DRW_001_BanVeNen') THEN
    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT SELECT, INSERT, UPDATE ON geo.drawing TO aito_app;
        GRANT SELECT, INSERT, UPDATE, DELETE ON geo.drawing_placement TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261215041709_DRW_001_BanVeNen') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261215041709_DRW_001_BanVeNen', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261215044818_SRC_001_KhoTepGoc') THEN
    CREATE TABLE ingest.source_file (
        project_id uuid NOT NULL,
        sha256 character varying(64) NOT NULL,
        kind character varying(16) NOT NULL,
        file_name character varying(260) NOT NULL,
        mime character varying(64),
        size_bytes bigint NOT NULL,
        created_at timestamp with time zone NOT NULL,
        created_by character varying(64) NOT NULL,
        CONSTRAINT pk_source_file PRIMARY KEY (project_id, sha256, kind),
        CONSTRAINT ck_source_file_kind CHECK (kind IN ('CSV','DRAWING','IMAGE')),
        CONSTRAINT fk_source_file_project_project_id FOREIGN KEY (project_id) REFERENCES core.project (project_id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261215044818_SRC_001_KhoTepGoc') THEN
    DO $$ BEGIN
      IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
        GRANT SELECT, INSERT ON ingest.source_file TO aito_app;
      END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261215044818_SRC_001_KhoTepGoc') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261215044818_SRC_001_KhoTepGoc', '10.0.16');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261215080623_DATA_001_GhiChuHoSoAdl200a') THEN
    UPDATE core.device_profile SET notes = 'Lệnh ASCII >>?1,ID,MEA; máy chủ gửi lệnh ACE qua MQTT TLS, USR-M100 truyền trong suốt (QĐ 26/11/2026). Giờ đo = giờ logger, máy chủ đọc (GTT) và chỉnh khi lệch > 2 s (STT). Chỉ lệnh đo và đọc/chỉnh giờ – không ghi cấu hình logger.'
    WHERE code = 'ACE_ADL200A_R01';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM core.__ef_migrations_history WHERE "migration_id" = '20261215080623_DATA_001_GhiChuHoSoAdl200a') THEN
    INSERT INTO core.__ef_migrations_history (migration_id, product_version)
    VALUES ('20261215080623_DATA_001_GhiChuHoSoAdl200a', '10.0.16');
    END IF;
END $EF$;
COMMIT;

