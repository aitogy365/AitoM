using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DS_001_AnToanDap : Migration
    {
        /// <summary>ops.xoa_vinh_vien mở rộng: thêm các bảng ds + eng.calibration_check (xóa vĩnh viễn dự án – có sao lưu JSON trả về).</summary>
        private const string XoaVinhVien = """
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
""";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "ds");

            migrationBuilder.CreateTable(
                name: "analysis_run",
                schema: "ds",
                columns: table => new
                {
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dam_id = table.Column<Guid>(type: "uuid", nullable: false),
                    module = table.Column<string>(type: "text", nullable: false),
                    subject = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    algorithm_version = table.Column<string>(type: "text", nullable: false),
                    config_revision = table.Column<int>(type: "integer", nullable: false),
                    input_fingerprint = table.Column<string>(type: "text", nullable: false),
                    data_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    data_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    calculated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    result = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_analysis_run1", x => x.run_id);
                    table.CheckConstraint("ck_ds_run_module", "module IN ('HST','SEEPAGE','THERMAL','JOINT','STABILITY','SECTION_FEM','ARCH3D','WEDGE','EVIDENCE','DRAIN','FLOW','UPLIFT','EROSION')");
                    table.ForeignKey(
                        name: "fk_analysis_run_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "attachment",
                schema: "ds",
                columns: table => new
                {
                    attachment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: true),
                    entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    file_name = table.Column<string>(type: "text", nullable: false),
                    content_type = table.Column<string>(type: "text", nullable: false),
                    bytes = table.Column<byte[]>(type: "bytea", nullable: false),
                    sha256 = table.Column<string>(type: "text", nullable: false),
                    uploaded_by = table.Column<string>(type: "text", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_attachment", x => x.attachment_id);
                    table.ForeignKey(
                        name: "fk_attachment_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dam_config",
                schema: "ds",
                columns: table => new
                {
                    config_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dam_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    config = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    change_reason = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dam_config", x => x.config_id);
                    table.ForeignKey(
                        name: "fk_dam_config_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "field_log",
                schema: "ds",
                columns: table => new
                {
                    entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dam_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "text", nullable: false),
                    author = table.Column<string>(type: "text", nullable: false),
                    text = table.Column<string>(type: "text", nullable: false),
                    checklist = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    turbid_or_material = table.Column<bool>(type: "boolean", nullable: false),
                    sinkhole_or_wet_spot = table.Column<bool>(type: "boolean", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_field_log", x => x.entry_id);
                    table.CheckConstraint("ck_ds_field_kind", "kind IN ('SHIFT','FIELD_CHECK')");
                    table.ForeignKey(
                        name: "fk_field_log_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notify_channel",
                schema: "ds",
                columns: table => new
                {
                    channel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    target = table.Column<string>(type: "text", nullable: false),
                    label = table.Column<string>(type: "text", nullable: false),
                    min_rank = table.Column<int>(type: "integer", nullable: false),
                    is_backup = table.Column<bool>(type: "boolean", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notify_channel", x => x.channel_id);
                    table.CheckConstraint("ck_ds_channel_kind", "kind IN ('EMAIL','TELEGRAM')");
                    table.ForeignKey(
                        name: "fk_notify_channel_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notify_delivery",
                schema: "ds",
                columns: table => new
                {
                    delivery_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    attempt = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    error = table.Column<string>(type: "text", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notify_delivery", x => x.delivery_id);
                });

            migrationBuilder.CreateTable(
                name: "report",
                schema: "ds",
                columns: table => new
                {
                    report_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dam_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scope = table.Column<string>(type: "text", nullable: false),
                    period_start = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    period_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    layer = table.Column<string>(type: "text", nullable: false),
                    format = table.Column<string>(type: "text", nullable: false),
                    source_revisions = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    sha256 = table.Column<string>(type: "text", nullable: false),
                    generated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    generated_by = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_report", x => x.report_id);
                    table.CheckConstraint("ck_ds_report_scope", "scope IN ('SHIFT','DAY','MONTH','EVENT')");
                    table.ForeignKey(
                        name: "fk_report_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "safety_event",
                schema: "ds",
                columns: table => new
                {
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dam_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dedup_key = table.Column<string>(type: "text", nullable: false),
                    source = table.Column<string>(type: "text", nullable: false),
                    mechanism = table.Column<string>(type: "text", nullable: false),
                    location = table.Column<string>(type: "text", nullable: false),
                    point_id = table.Column<Guid>(type: "uuid", nullable: true),
                    alarm_episode_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rule_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rule_revision = table.Column<int>(type: "integer", nullable: true),
                    level_rank = table.Column<int>(type: "integer", nullable: false),
                    level_code = table.Column<string>(type: "text", nullable: true),
                    level_label = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    data_quality = table.Column<string>(type: "text", nullable: false),
                    assessment = table.Column<string>(type: "text", nullable: false),
                    condition_active = table.Column<bool>(type: "boolean", nullable: false),
                    title_vi = table.Column<string>(type: "text", nullable: false),
                    message_vi = table.Column<string>(type: "text", nullable: false),
                    action_vi = table.Column<string>(type: "text", nullable: true),
                    responsible = table.Column<string>(type: "text", nullable: true),
                    evidence = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    escalation_level = table.Column<int>(type: "integer", nullable: false),
                    duplicate_of = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_safety_event", x => x.event_id);
                    table.CheckConstraint("ck_ds_event_source", "source IN ('ALARM','ANALYSIS','FIELD','DATA_LOSS')");
                    table.CheckConstraint("ck_ds_event_status", "status IN ('NEW','ACKNOWLEDGED','INVESTIGATING','ACTION_PENDING','RESOLVED','CLOSED','REOPENED','DUPLICATE_LINKED','CANNOT_VERIFY')");
                    table.ForeignKey(
                        name: "fk_safety_event_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "event_action",
                schema: "ds",
                columns: table => new
                {
                    action_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<string>(type: "text", nullable: false),
                    action_type = table.Column<string>(type: "text", nullable: false),
                    actor = table.Column<string>(type: "text", nullable: false),
                    from_status = table.Column<string>(type: "text", nullable: true),
                    to_status = table.Column<string>(type: "text", nullable: true),
                    note = table.Column<string>(type: "text", nullable: true),
                    data = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_event_action", x => x.action_id);
                    table.ForeignKey(
                        name: "fk_event_action_safety_event_event_id",
                        column: x => x.event_id,
                        principalSchema: "ds",
                        principalTable: "safety_event",
                        principalColumn: "event_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_analysis_run_dam_id_module_subject_calculated_at",
                schema: "ds",
                table: "analysis_run",
                columns: new[] { "dam_id", "module", "subject", "calculated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_analysis_run_dam_id_module_subject_input_fingerprint_config",
                schema: "ds",
                table: "analysis_run",
                columns: new[] { "dam_id", "module", "subject", "input_fingerprint", "config_revision", "algorithm_version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_analysis_run_project_id",
                schema: "ds",
                table: "analysis_run",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_attachment_entry_id",
                schema: "ds",
                table: "attachment",
                column: "entry_id");

            migrationBuilder.CreateIndex(
                name: "ix_attachment_event_id",
                schema: "ds",
                table: "attachment",
                column: "event_id");

            migrationBuilder.CreateIndex(
                name: "ix_attachment_project_id",
                schema: "ds",
                table: "attachment",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_dam_config_dam_id_revision",
                schema: "ds",
                table: "dam_config",
                columns: new[] { "dam_id", "revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dam_config_project_id",
                schema: "ds",
                table: "dam_config",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ux_dam_config_current",
                schema: "ds",
                table: "dam_config",
                column: "dam_id",
                unique: true,
                filter: "superseded_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_event_action_event_id_at",
                schema: "ds",
                table: "event_action",
                columns: new[] { "event_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_event_action_idempotency_key",
                schema: "ds",
                table: "event_action",
                column: "idempotency_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_field_log_dam_id_at",
                schema: "ds",
                table: "field_log",
                columns: new[] { "dam_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_field_log_project_id",
                schema: "ds",
                table: "field_log",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_notify_channel_project_id",
                schema: "ds",
                table: "notify_channel",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_notify_delivery_event_id_at",
                schema: "ds",
                table: "notify_delivery",
                columns: new[] { "event_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_report_dam_id_scope_period_start_layer_version",
                schema: "ds",
                table: "report",
                columns: new[] { "dam_id", "scope", "period_start", "layer", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_report_project_id",
                schema: "ds",
                table: "report",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_safety_event_alarm_episode_id",
                schema: "ds",
                table: "safety_event",
                column: "alarm_episode_id");

            migrationBuilder.CreateIndex(
                name: "ix_safety_event_project_id_status_level_rank",
                schema: "ds",
                table: "safety_event",
                columns: new[] { "project_id", "status", "level_rank" });

            migrationBuilder.CreateIndex(
                name: "ux_ds_event_open_dedup",
                schema: "ds",
                table: "safety_event",
                column: "dedup_key",
                unique: true,
                filter: "status NOT IN ('CLOSED','DUPLICATE_LINKED')");

            // Quyền + bất biến + xóa vĩnh viễn (giống FC_001): lần phân tích và thao tác sự kiện không sửa / xóa được (chỉ qua ops.xoa_vinh_vien).
            migrationBuilder.Sql("""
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
CREATE TRIGGER tg_bat_bien BEFORE UPDATE OR DELETE ON ds.report FOR EACH ROW EXECUTE FUNCTION ds.chan_sua();
""" + XoaVinhVien);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "analysis_run",
                schema: "ds");

            migrationBuilder.DropTable(
                name: "attachment",
                schema: "ds");

            migrationBuilder.DropTable(
                name: "dam_config",
                schema: "ds");

            migrationBuilder.DropTable(
                name: "event_action",
                schema: "ds");

            migrationBuilder.DropTable(
                name: "field_log",
                schema: "ds");

            migrationBuilder.DropTable(
                name: "notify_channel",
                schema: "ds");

            migrationBuilder.DropTable(
                name: "notify_delivery",
                schema: "ds");

            migrationBuilder.DropTable(
                name: "report",
                schema: "ds");

            migrationBuilder.DropTable(
                name: "safety_event",
                schema: "ds");
        }
    }
}
