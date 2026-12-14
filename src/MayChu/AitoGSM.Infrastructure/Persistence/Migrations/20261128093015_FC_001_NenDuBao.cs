using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FC_001_NenDuBao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "fc");

            migrationBuilder.CreateTable(
                name: "job",
                schema: "fc",
                columns: table => new
                {
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    payload = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    progress = table.Column<double>(type: "double precision", nullable: false),
                    cancel_requested = table.Column<bool>(type: "boolean", nullable: false),
                    leased_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    error = table.Column<string>(type: "text", nullable: true),
                    result_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_job", x => x.job_id);
                    table.CheckConstraint("ck_job_status", "status IN ('QUEUED','RUNNING','DONE','FAILED','CANCELLED')");
                });

            migrationBuilder.CreateTable(
                name: "load_event",
                schema: "fc",
                columns: table => new
                {
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    structure_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "text", nullable: false),
                    point_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    start_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    end_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    value = table.Column<double>(type: "double precision", nullable: true),
                    unit = table.Column<string>(type: "text", nullable: true),
                    note = table.Column<string>(type: "text", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    superseded_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    change_reason = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_load_event", x => x.event_id);
                    table.CheckConstraint("ck_load_event_interval", "end_at IS NULL OR end_at > start_at");
                    table.CheckConstraint("ck_load_event_kind", "kind IN ('FILL','HOLD','UNLOAD','EXCAVATE','SUPPORT','DEWATER','LOAD')");
                    table.ForeignKey(
                        name: "fk_load_event_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "manual_correction",
                schema: "fc",
                columns: table => new
                {
                    correction_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    measurement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    measured_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    old_source_sample_id = table.Column<string>(type: "text", nullable: false),
                    new_source_sample_id = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_manual_correction", x => x.correction_id);
                    table.ForeignKey(
                        name: "fk_manual_correction_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "manual_source",
                schema: "fc",
                columns: table => new
                {
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_identity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_manual_source", x => x.project_id);
                    table.ForeignKey(
                        name: "fk_manual_source_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_manual_source_source_identity_source_identity_id",
                        column: x => x.source_identity_id,
                        principalSchema: "core",
                        principalTable: "source_identity",
                        principalColumn: "source_identity_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "model_version",
                schema: "fc",
                columns: table => new
                {
                    model_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    problem = table.Column<string>(type: "text", nullable: false),
                    algorithm = table.Column<string>(type: "text", nullable: false),
                    algorithm_version = table.Column<string>(type: "text", nullable: false),
                    measurement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    window_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    window_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    load_event_id = table.Column<Guid>(type: "uuid", nullable: true),
                    @params = table.Column<JsonDocument>(name: "params", type: "jsonb", nullable: false),
                    data_cutoff = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    input_fingerprint = table.Column<string>(type: "text", nullable: false),
                    result = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    acceptance = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    valid_status = table.Column<string>(type: "text", nullable: false),
                    approval_status = table.Column<string>(type: "text", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    approved_by = table.Column<string>(type: "text", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_note = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_model_version", x => x.model_id);
                    table.CheckConstraint("ck_model_approval", "approval_status IN ('DRAFT','APPROVED','REJECTED')");
                    table.CheckConstraint("ck_model_window", "window_to > window_from");
                    table.ForeignKey(
                        name: "fk_model_version_measurements_measurement_id",
                        column: x => x.measurement_id,
                        principalSchema: "core",
                        principalTable: "measurement",
                        principalColumn: "measurement_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_model_version_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "scenario",
                schema: "fc",
                columns: table => new
                {
                    scenario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    inputs = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_scenario", x => x.scenario_id);
                    table.ForeignKey(
                        name: "fk_scenario_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "series_role",
                schema: "fc",
                columns: table => new
                {
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    measurement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    structure_id = table.Column<Guid>(type: "uuid", nullable: true),
                    role = table.Column<string>(type: "text", nullable: false),
                    sign = table.Column<short>(type: "smallint", nullable: false),
                    baseline_id = table.Column<Guid>(type: "uuid", nullable: true),
                    group_code = table.Column<string>(type: "text", nullable: true),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    change_reason = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_series_role", x => x.role_id);
                    table.CheckConstraint("ck_series_role", "role IN ('SETTLEMENT','MARK_ELEVATION','EMBANKMENT_HEIGHT','EXCAVATION_DEPTH','LOAD','RESERVOIR_UP','RESERVOIR_DOWN','GROUNDWATER','PORE_PRESSURE','HEAD','AIR_TEMP','CONCRETE_TEMP','RAIN','BAROMETRIC','DISP_X','DISP_Y','DISP_Z','WALL_DISP')");
                    table.CheckConstraint("ck_series_role_interval", "effective_to IS NULL OR effective_to > effective_from");
                    table.CheckConstraint("ck_series_role_sign", "sign IN (-1, 1)");
                    table.ForeignKey(
                        name: "fk_series_role_baseline_version_baseline_id",
                        column: x => x.baseline_id,
                        principalSchema: "eng",
                        principalTable: "baseline_version",
                        principalColumn: "baseline_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_series_role_measurements_measurement_id",
                        column: x => x.measurement_id,
                        principalSchema: "core",
                        principalTable: "measurement",
                        principalColumn: "measurement_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_series_role_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "structure_profile",
                schema: "fc",
                columns: table => new
                {
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    structure_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    vertical_datum = table.Column<string>(type: "text", nullable: true),
                    crs_code = table.Column<string>(type: "text", nullable: true),
                    @params = table.Column<JsonDocument>(name: "params", type: "jsonb", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    change_reason = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_structure_profile", x => x.version_id);
                    table.CheckConstraint("ck_structure_kind", "kind IN ('DAM_GRAVITY','DAM_RCC','DAM_ARCH','DAM_EARTH','DAM_ROCKFILL','DAM_CFRD','EXCAVATION','EMBANKMENT_SOFT_GROUND','BUILDING','INDUSTRIAL','EQUIPMENT_FOUNDATION','TANK','SILO')");
                    table.ForeignKey(
                        name: "fk_structure_profile_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "survey_epoch",
                schema: "fc",
                columns: table => new
                {
                    epoch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    structure_id = table.Column<Guid>(type: "uuid", nullable: true),
                    epoch_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    method = table.Column<string>(type: "text", nullable: false),
                    adjustment_source = table.Column<string>(type: "text", nullable: false),
                    software = table.Column<string>(type: "text", nullable: true),
                    report_sha256 = table.Column<string>(type: "text", nullable: true),
                    batch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    stats = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    points = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    note = table.Column<string>(type: "text", nullable: true),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_survey_epoch", x => x.epoch_id);
                    table.CheckConstraint("ck_epoch_method", "method IN ('LEVELING','TOTAL_STATION','GNSS','PLUMB','MANUAL')");
                    table.CheckConstraint("ck_epoch_source", "adjustment_source IN ('AITO_LEVELNET','AITO_PLANNET','EXTERNAL','NONE')");
                    table.ForeignKey(
                        name: "fk_survey_epoch_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "forecast_run",
                schema: "fc",
                columns: table => new
                {
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    model_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scenario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    origin_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    horizon_days = table.Column<double>(type: "double precision", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    series = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    outputs = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    warnings = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    u_confirmed_by = table.Column<string>(type: "text", nullable: true),
                    u_confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_forecast_run", x => x.run_id);
                    table.ForeignKey(
                        name: "fk_forecast_run_model_version_model_id",
                        column: x => x.model_id,
                        principalSchema: "fc",
                        principalTable: "model_version",
                        principalColumn: "model_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_forecast_run_scenario_scenario_id",
                        column: x => x.scenario_id,
                        principalSchema: "fc",
                        principalTable: "scenario",
                        principalColumn: "scenario_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_forecast_run_model_id",
                schema: "fc",
                table: "forecast_run",
                column: "model_id");

            migrationBuilder.CreateIndex(
                name: "ix_forecast_run_project_id_created_at",
                schema: "fc",
                table: "forecast_run",
                columns: new[] { "project_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_forecast_run_scenario_id",
                schema: "fc",
                table: "forecast_run",
                column: "scenario_id");

            migrationBuilder.CreateIndex(
                name: "ix_job_project_id",
                schema: "fc",
                table: "job",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_job_status_created_at",
                schema: "fc",
                table: "job",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_load_event_project_id_start_at",
                schema: "fc",
                table: "load_event",
                columns: new[] { "project_id", "start_at" });

            migrationBuilder.CreateIndex(
                name: "ix_manual_correction_measurement_id_measured_at",
                schema: "fc",
                table: "manual_correction",
                columns: new[] { "measurement_id", "measured_at" });

            migrationBuilder.CreateIndex(
                name: "ix_manual_correction_old_source_sample_id",
                schema: "fc",
                table: "manual_correction",
                column: "old_source_sample_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_manual_correction_project_id",
                schema: "fc",
                table: "manual_correction",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_manual_source_source_identity_id",
                schema: "fc",
                table: "manual_source",
                column: "source_identity_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_model_version_measurement_id",
                schema: "fc",
                table: "model_version",
                column: "measurement_id");

            migrationBuilder.CreateIndex(
                name: "ix_model_version_project_id_measurement_id_created_at",
                schema: "fc",
                table: "model_version",
                columns: new[] { "project_id", "measurement_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_scenario_project_id",
                schema: "fc",
                table: "scenario",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_series_role_baseline_id",
                schema: "fc",
                table: "series_role",
                column: "baseline_id");

            migrationBuilder.CreateIndex(
                name: "ix_series_role_measurement_id",
                schema: "fc",
                table: "series_role",
                column: "measurement_id");

            migrationBuilder.CreateIndex(
                name: "ix_series_role_project_id_role",
                schema: "fc",
                table: "series_role",
                columns: new[] { "project_id", "role" });

            migrationBuilder.CreateIndex(
                name: "ix_structure_profile_project_id",
                schema: "fc",
                table: "structure_profile",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_structure_profile_structure_id",
                schema: "fc",
                table: "structure_profile",
                column: "structure_id",
                unique: true,
                filter: "superseded_at IS NULL AND deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_survey_epoch_project_id_epoch_at",
                schema: "fc",
                table: "survey_epoch",
                columns: new[] { "project_id", "epoch_at" });
            migrationBuilder.Sql("""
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
""");

            // Hàm xóa vĩnh viễn thêm fc.* – CREATE OR REPLACE, bản gốc co-so-du-lieu/postgres/xoa-vinh-vien.sql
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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // trả hàm xóa vĩnh viễn về bản TRUYEN_001 (không có fc.*) trước khi xóa bảng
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
            migrationBuilder.Sql("""
DROP TRIGGER IF EXISTS tg_model_version_bat_bien ON fc.model_version;
DROP TRIGGER IF EXISTS tg_forecast_run_bat_bien ON fc.forecast_run;
DROP TRIGGER IF EXISTS tg_scenario_bat_bien ON fc.scenario;
DROP FUNCTION IF EXISTS fc.chan_sua_mo_hinh();
DROP FUNCTION IF EXISTS fc.chan_sua_du_bao();
DROP FUNCTION IF EXISTS fc.chan_sua_kich_ban();
""");

            migrationBuilder.DropTable(
                name: "forecast_run",
                schema: "fc");

            migrationBuilder.DropTable(
                name: "job",
                schema: "fc");

            migrationBuilder.DropTable(
                name: "load_event",
                schema: "fc");

            migrationBuilder.DropTable(
                name: "manual_correction",
                schema: "fc");

            migrationBuilder.DropTable(
                name: "manual_source",
                schema: "fc");

            migrationBuilder.DropTable(
                name: "series_role",
                schema: "fc");

            migrationBuilder.DropTable(
                name: "structure_profile",
                schema: "fc");

            migrationBuilder.DropTable(
                name: "survey_epoch",
                schema: "fc");

            migrationBuilder.DropTable(
                name: "model_version",
                schema: "fc");

            migrationBuilder.DropTable(
                name: "scenario",
                schema: "fc");
        }
    }
}
