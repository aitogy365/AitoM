using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FC_002_ThuocTinhDiem : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "point_attr",
                schema: "fc",
                columns: table => new
                {
                    attr_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    point_id = table.Column<Guid>(type: "uuid", nullable: false),
                    x = table.Column<double>(type: "double precision", nullable: true),
                    y = table.Column<double>(type: "double precision", nullable: true),
                    z = table.Column<double>(type: "double precision", nullable: true),
                    crs_code = table.Column<string>(type: "text", nullable: true),
                    section_code = table.Column<string>(type: "text", nullable: true),
                    offset_m = table.Column<double>(type: "double precision", nullable: true),
                    chainage = table.Column<string>(type: "text", nullable: true),
                    zone = table.Column<string>(type: "text", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    change_reason = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_point_attr", x => x.attr_id);
                    table.ForeignKey(
                        name: "fk_point_attr_monitoring_point_point_id",
                        column: x => x.point_id,
                        principalSchema: "core",
                        principalTable: "monitoring_point",
                        principalColumn: "point_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_point_attr_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_point_attr_point_id",
                schema: "fc",
                table: "point_attr",
                column: "point_id",
                unique: true,
                filter: "superseded_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_point_attr_project_id_section_code",
                schema: "fc",
                table: "point_attr",
                columns: new[] { "project_id", "section_code" });
            migrationBuilder.Sql("""
DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
    GRANT SELECT, INSERT, UPDATE ON fc.point_attr TO aito_app;
  END IF;
END $$;
""");

            // Hàm xóa vĩnh viễn thêm fc.point_attr – CREATE OR REPLACE, bản gốc co-so-du-lieu/postgres/xoa-vinh-vien.sql
            migrationBuilder.Sql("""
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
""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // trả hàm xóa vĩnh viễn về bản FC_001 trước khi xóa bảng
            migrationBuilder.Sql("""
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
""");

            migrationBuilder.DropTable(
                name: "point_attr",
                schema: "fc");
        }
    }
}
