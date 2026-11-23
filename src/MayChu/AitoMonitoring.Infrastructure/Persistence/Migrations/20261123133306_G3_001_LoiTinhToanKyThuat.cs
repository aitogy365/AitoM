using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class G3_001_LoiTinhToanKyThuat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "eng");

            migrationBuilder.AddColumn<string>(
                name: "sensor_profile_code",
                schema: "core",
                table: "physical_sensor",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "baseline_version",
                schema: "eng",
                columns: table => new
                {
                    baseline_id = table.Column<Guid>(type: "uuid", nullable: false),
                    measurement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    value = table.Column<double>(type: "double precision", nullable: false),
                    unit = table.Column<string>(type: "text", nullable: false),
                    period_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    period_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    method = table.Column<string>(type: "text", nullable: false),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    approved_by = table.Column<string>(type: "text", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    note = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_baseline_version", x => x.baseline_id);
                    table.CheckConstraint("ck_baseline_interval", "effective_to IS NULL OR effective_to > effective_from");
                    table.CheckConstraint("ck_baseline_period", "period_to > period_from");
                    table.CheckConstraint("ck_baseline_status", "status IN ('DRAFT','APPROVED','REJECTED')");
                    table.ForeignKey(
                        name: "fk_baseline_version_measurements_measurement_id",
                        column: x => x.measurement_id,
                        principalSchema: "core",
                        principalTable: "measurement",
                        principalColumn: "measurement_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "calibration_version",
                schema: "eng",
                columns: table => new
                {
                    calibration_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sensor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    certificate_no = table.Column<string>(type: "text", nullable: false),
                    coefficients = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    output_unit = table.Column<string>(type: "text", nullable: false),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    approved_by = table.Column<string>(type: "text", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    note = table.Column<string>(type: "text", nullable: true),
                    certificate_file = table.Column<byte[]>(type: "bytea", nullable: true),
                    certificate_file_name = table.Column<string>(type: "text", nullable: true),
                    certificate_sha256 = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_calibration_version", x => x.calibration_id);
                    table.CheckConstraint("ck_calibration_interval", "effective_to IS NULL OR effective_to > effective_from");
                    table.CheckConstraint("ck_calibration_status", "status IN ('DRAFT','APPROVED','REJECTED')");
                    table.ForeignKey(
                        name: "fk_calibration_version_physical_sensor_sensor_id",
                        column: x => x.sensor_id,
                        principalSchema: "core",
                        principalTable: "physical_sensor",
                        principalColumn: "sensor_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "formula_version",
                schema: "eng",
                columns: table => new
                {
                    formula_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    output_measurement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sensor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method = table.Column<string>(type: "text", nullable: false),
                    frequency_measurement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    temperature_measurement_id = table.Column<Guid>(type: "uuid", nullable: true),
                    parameters = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    approved_by = table.Column<string>(type: "text", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    note = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_formula_version", x => x.formula_id);
                    table.CheckConstraint("ck_formula_interval", "effective_to IS NULL OR effective_to > effective_from");
                    table.CheckConstraint("ck_formula_status", "status IN ('DRAFT','APPROVED','REJECTED')");
                    table.ForeignKey(
                        name: "fk_formula_version_measurements_frequency_measurement_id",
                        column: x => x.frequency_measurement_id,
                        principalSchema: "core",
                        principalTable: "measurement",
                        principalColumn: "measurement_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_formula_version_measurements_output_measurement_id",
                        column: x => x.output_measurement_id,
                        principalSchema: "core",
                        principalTable: "measurement",
                        principalColumn: "measurement_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_formula_version_measurements_temperature_measurement_id",
                        column: x => x.temperature_measurement_id,
                        principalSchema: "core",
                        principalTable: "measurement",
                        principalColumn: "measurement_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_formula_version_physical_sensor_sensor_id",
                        column: x => x.sensor_id,
                        principalSchema: "core",
                        principalTable: "physical_sensor",
                        principalColumn: "sensor_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_formula_version_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sensor_profile",
                schema: "eng",
                columns: table => new
                {
                    code = table.Column<string>(type: "text", nullable: false),
                    manufacturer = table.Column<string>(type: "text", nullable: false),
                    model_code = table.Column<string>(type: "text", nullable: false),
                    sensor_group = table.Column<string>(type: "text", nullable: false),
                    allowed_methods = table.Column<string[]>(type: "text[]", nullable: false),
                    source_doc = table.Column<string>(type: "text", nullable: false),
                    verification_level = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    notes = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sensor_profile", x => x.code);
                    table.CheckConstraint("ck_sensor_profile_level", "verification_level BETWEEN 1 AND 4");
                    table.CheckConstraint("ck_sensor_profile_status", "status IN ('DRAFT','VERIFIED','REJECTED')");
                });

            migrationBuilder.CreateTable(
                name: "zero_reading",
                schema: "eng",
                columns: table => new
                {
                    zero_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sensor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    r0digit = table.Column<double>(type: "double precision", nullable: false),
                    t0celsius = table.Column<double>(type: "double precision", nullable: true),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    method = table.Column<string>(type: "text", nullable: false),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    approved_by = table.Column<string>(type: "text", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    note = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zero_reading", x => x.zero_id);
                    table.CheckConstraint("ck_zero_interval", "effective_to IS NULL OR effective_to > effective_from");
                    table.CheckConstraint("ck_zero_status", "status IN ('DRAFT','APPROVED','REJECTED')");
                    table.ForeignKey(
                        name: "fk_zero_reading_physical_sensor_sensor_id",
                        column: x => x.sensor_id,
                        principalSchema: "core",
                        principalTable: "physical_sensor",
                        principalColumn: "sensor_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "calculation_run",
                schema: "eng",
                columns: table => new
                {
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    formula_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    from_time = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    to_time = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    input_count = table.Column<int>(type: "integer", nullable: false),
                    result_count = table.Column<int>(type: "integer", nullable: false),
                    unavailable_count = table.Column<int>(type: "integer", nullable: false),
                    engine_version = table.Column<string>(type: "text", nullable: false),
                    requested_by = table.Column<string>(type: "text", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: true),
                    error = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_calculation_run", x => x.run_id);
                    table.CheckConstraint("ck_run_kind", "kind IN ('AUTO','RECALC')");
                    table.CheckConstraint("ck_run_status", "status IN ('RUNNING','DONE','FAILED')");
                    table.ForeignKey(
                        name: "fk_calculation_run_formula_version_formula_id",
                        column: x => x.formula_id,
                        principalSchema: "eng",
                        principalTable: "formula_version",
                        principalColumn: "formula_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "formula_watermark",
                schema: "eng",
                columns: table => new
                {
                    formula_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_persisted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_formula_watermark", x => x.formula_id);
                    table.ForeignKey(
                        name: "fk_formula_watermark_formula_version_formula_id",
                        column: x => x.formula_id,
                        principalSchema: "eng",
                        principalTable: "formula_version",
                        principalColumn: "formula_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "eng",
                table: "sensor_profile",
                columns: new[] { "code", "allowed_methods", "manufacturer", "model_code", "notes", "sensor_group", "source_doc", "status", "verification_level" },
                values: new object[,]
                {
                    { "BGK_4500SV", new[] { "VW_BGK_LINEAR", "VW_BGK_POLY2" }, "BGK", "4500SV/SVR", "Áp kế/đo mực nước dây rung có thông hơi. Hệ số G/K hoặc A/B/K theo Inspection Certificate của từng serial; C tính lại từ zero hiện trường.", "VW-PZ", "BGK-4500SV/SVR Vibrating Wire Water Level Meter – Installation and Operation Manual Rev. A 2025 (thư mục DAQ/Geositer)", "VERIFIED", 2 },
                    { "GEOSITER_VW_CRACK", new[] { "VW_GEOSITER_CRACK_LINEAR" }, "Geositer", "VW Crack Meter", "D = (R1−R0)·G + (T1−T0)·K. Ví dụ số trong tài liệu hãng sai số học (12.446 thay vì 3.916 mm) – G3-R07, đã hỏi hãng.", "VW-JM", "Geositer Vibrating Wire Crack Meter manual §5.1", "VERIFIED", 2 }
                });

            migrationBuilder.CreateIndex(
                name: "ix_physical_sensor_sensor_profile_code",
                schema: "core",
                table: "physical_sensor",
                column: "sensor_profile_code");

            migrationBuilder.CreateIndex(
                name: "ix_baseline_version_measurement_id_effective_from",
                schema: "eng",
                table: "baseline_version",
                columns: new[] { "measurement_id", "effective_from" });

            migrationBuilder.CreateIndex(
                name: "ix_calculation_run_formula_id",
                schema: "eng",
                table: "calculation_run",
                column: "formula_id");

            migrationBuilder.CreateIndex(
                name: "ix_calculation_run_project_id_started_at",
                schema: "eng",
                table: "calculation_run",
                columns: new[] { "project_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ix_calibration_version_sensor_id_effective_from",
                schema: "eng",
                table: "calibration_version",
                columns: new[] { "sensor_id", "effective_from" });

            migrationBuilder.CreateIndex(
                name: "ix_formula_version_frequency_measurement_id",
                schema: "eng",
                table: "formula_version",
                column: "frequency_measurement_id");

            migrationBuilder.CreateIndex(
                name: "ix_formula_version_output_measurement_id_effective_from",
                schema: "eng",
                table: "formula_version",
                columns: new[] { "output_measurement_id", "effective_from" });

            migrationBuilder.CreateIndex(
                name: "ix_formula_version_project_id",
                schema: "eng",
                table: "formula_version",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_formula_version_sensor_id",
                schema: "eng",
                table: "formula_version",
                column: "sensor_id");

            migrationBuilder.CreateIndex(
                name: "ix_formula_version_temperature_measurement_id",
                schema: "eng",
                table: "formula_version",
                column: "temperature_measurement_id");

            migrationBuilder.CreateIndex(
                name: "ix_zero_reading_sensor_id_effective_from",
                schema: "eng",
                table: "zero_reading",
                columns: new[] { "sensor_id", "effective_from" });

            migrationBuilder.AddForeignKey(
                name: "fk_physical_sensor_sensor_profile_sensor_profile_code",
                schema: "core",
                table: "physical_sensor",
                column: "sensor_profile_code",
                principalSchema: "eng",
                principalTable: "sensor_profile",
                principalColumn: "code",
                onDelete: ReferentialAction.Restrict);

            // Bản ĐÃ DUYỆT (chưa bị thay) của cùng đối tượng không được chồng lấn hiệu lực (REQ-ENG-012; SE-T19).
            migrationBuilder.Sql(@"
ALTER TABLE eng.calibration_version ADD CONSTRAINT ex_calibration_approved_no_overlap EXCLUDE USING gist (
  sensor_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&) WHERE (status = 'APPROVED' AND superseded_at IS NULL);
ALTER TABLE eng.zero_reading ADD CONSTRAINT ex_zero_approved_no_overlap EXCLUDE USING gist (
  sensor_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&) WHERE (status = 'APPROVED' AND superseded_at IS NULL);
ALTER TABLE eng.baseline_version ADD CONSTRAINT ex_baseline_approved_no_overlap EXCLUDE USING gist (
  measurement_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&) WHERE (status = 'APPROVED' AND superseded_at IS NULL);
ALTER TABLE eng.formula_version ADD CONSTRAINT ex_formula_approved_no_overlap EXCLUDE USING gist (
  output_measurement_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&) WHERE (status = 'APPROVED' AND superseded_at IS NULL);");

            // Vai trò ứng dụng (chỉ có trên VPS): quyền tối thiểu – không DELETE.
            migrationBuilder.Sql(@"
DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
    GRANT USAGE ON SCHEMA eng TO aito_app;
    GRANT SELECT ON eng.sensor_profile TO aito_app;
    GRANT SELECT, INSERT, UPDATE ON eng.calibration_version, eng.zero_reading, eng.baseline_version, eng.formula_version,
      eng.calculation_run, eng.formula_watermark TO aito_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE eng.calibration_version DROP CONSTRAINT IF EXISTS ex_calibration_approved_no_overlap; ALTER TABLE eng.zero_reading DROP CONSTRAINT IF EXISTS ex_zero_approved_no_overlap; ALTER TABLE eng.baseline_version DROP CONSTRAINT IF EXISTS ex_baseline_approved_no_overlap; ALTER TABLE eng.formula_version DROP CONSTRAINT IF EXISTS ex_formula_approved_no_overlap;");
            migrationBuilder.DropForeignKey(
                name: "fk_physical_sensor_sensor_profile_sensor_profile_code",
                schema: "core",
                table: "physical_sensor");

            migrationBuilder.DropTable(
                name: "baseline_version",
                schema: "eng");

            migrationBuilder.DropTable(
                name: "calculation_run",
                schema: "eng");

            migrationBuilder.DropTable(
                name: "calibration_version",
                schema: "eng");

            migrationBuilder.DropTable(
                name: "formula_watermark",
                schema: "eng");

            migrationBuilder.DropTable(
                name: "sensor_profile",
                schema: "eng");

            migrationBuilder.DropTable(
                name: "zero_reading",
                schema: "eng");

            migrationBuilder.DropTable(
                name: "formula_version",
                schema: "eng");

            migrationBuilder.DropIndex(
                name: "ix_physical_sensor_sensor_profile_code",
                schema: "core",
                table: "physical_sensor");

            migrationBuilder.DropColumn(
                name: "sensor_profile_code",
                schema: "core",
                table: "physical_sensor");
        }
    }
}
