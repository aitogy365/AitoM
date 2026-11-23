using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class G1_002_ThucTheThietBi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "collector",
                schema: "core",
                columns: table => new
                {
                    collector_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_identity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    software_version = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_collector", x => x.collector_id);
                    table.ForeignKey(
                        name: "fk_collector_source_identity_source_identity_id",
                        column: x => x.source_identity_id,
                        principalSchema: "core",
                        principalTable: "source_identity",
                        principalColumn: "source_identity_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "datalogger",
                schema: "core",
                columns: table => new
                {
                    datalogger_id = table.Column<Guid>(type: "uuid", nullable: false),
                    manufacturer = table.Column<string>(type: "text", nullable: false),
                    model_code = table.Column<string>(type: "text", nullable: false),
                    serial_number = table.Column<string>(type: "text", nullable: false),
                    firmware_version = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_datalogger", x => x.datalogger_id);
                });

            migrationBuilder.CreateTable(
                name: "monitoring_point",
                schema: "core",
                columns: table => new
                {
                    point_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    point_type = table.Column<string>(type: "text", nullable: false),
                    structure_element = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_monitoring_point", x => x.point_id);
                    table.ForeignKey(
                        name: "fk_monitoring_point_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "physical_sensor",
                schema: "core",
                columns: table => new
                {
                    sensor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    manufacturer = table.Column<string>(type: "text", nullable: false),
                    model_code = table.Column<string>(type: "text", nullable: false),
                    serial_number = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_physical_sensor", x => x.sensor_id);
                });

            migrationBuilder.CreateTable(
                name: "station",
                schema: "core",
                columns: table => new
                {
                    station_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_station", x => x.station_id);
                    table.ForeignKey(
                        name: "fk_station_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "unit",
                schema: "core",
                columns: table => new
                {
                    code = table.Column<string>(type: "text", nullable: false, collation: "C"),
                    dimension = table.Column<string>(type: "text", nullable: false),
                    name_vi = table.Column<string>(type: "text", nullable: false),
                    name_en = table.Column<string>(type: "text", nullable: false),
                    to_si_factor = table.Column<double>(type: "double precision", nullable: false),
                    to_si_offset = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_unit", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "physical_channel",
                schema: "core",
                columns: table => new
                {
                    channel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    datalogger_id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel_code = table.Column<string>(type: "text", nullable: false),
                    signal_kind = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_physical_channel", x => x.channel_id);
                    table.ForeignKey(
                        name: "fk_physical_channel_datalogger_datalogger_id",
                        column: x => x.datalogger_id,
                        principalSchema: "core",
                        principalTable: "datalogger",
                        principalColumn: "datalogger_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "measurement_element",
                schema: "core",
                columns: table => new
                {
                    element_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sensor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    element_code = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_measurement_element", x => x.element_id);
                    table.ForeignKey(
                        name: "fk_measurement_element_physical_sensor_sensor_id",
                        column: x => x.sensor_id,
                        principalSchema: "core",
                        principalTable: "physical_sensor",
                        principalColumn: "sensor_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "station_device_assignment",
                schema: "core",
                columns: table => new
                {
                    assignment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    station_id = table.Column<Guid>(type: "uuid", nullable: false),
                    device_kind = table.Column<string>(type: "text", nullable: false),
                    device_id = table.Column<Guid>(type: "uuid", nullable: false),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    change_reason = table.Column<string>(type: "text", nullable: false),
                    changed_by = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_station_device_assignment", x => x.assignment_id);
                    table.CheckConstraint("ck_sda_interval", "effective_to IS NULL OR effective_to > effective_from");
                    table.CheckConstraint("ck_sda_kind", "device_kind IN ('DATALOGGER','COLLECTOR')");
                    table.ForeignKey(
                        name: "fk_station_device_assignment_station_station_id",
                        column: x => x.station_id,
                        principalSchema: "core",
                        principalTable: "station",
                        principalColumn: "station_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "installation_version",
                schema: "core",
                columns: table => new
                {
                    installation_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    point_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sensor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    element_id = table.Column<Guid>(type: "uuid", nullable: true),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    change_reason = table.Column<string>(type: "text", nullable: false),
                    changed_by = table.Column<string>(type: "text", nullable: false),
                    source_doc_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_installation_version", x => x.installation_version_id);
                    table.CheckConstraint("ck_installation_interval", "effective_to IS NULL OR effective_to > effective_from");
                    table.ForeignKey(
                        name: "fk_installation_version_measurement_element_element_id",
                        column: x => x.element_id,
                        principalSchema: "core",
                        principalTable: "measurement_element",
                        principalColumn: "element_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_installation_version_monitoring_point_point_id",
                        column: x => x.point_id,
                        principalSchema: "core",
                        principalTable: "monitoring_point",
                        principalColumn: "point_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_installation_version_physical_sensor_sensor_id",
                        column: x => x.sensor_id,
                        principalSchema: "core",
                        principalTable: "physical_sensor",
                        principalColumn: "sensor_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "core",
                table: "unit",
                columns: new[] { "code", "dimension", "name_en", "name_vi", "to_si_factor", "to_si_offset" },
                values: new object[,]
                {
                    { "%", "dimensionless", "percent", "phần trăm", 0.01, 0.0 },
                    { "°", "angle", "degree (angle)", "độ (góc)", 0.017453292519943295, 0.0 },
                    { "°C", "temperature", "degree Celsius", "độ C", 1.0, 273.14999999999998 },
                    { "1", "dimensionless", "dimensionless", "không thứ nguyên", 1.0, 0.0 },
                    { "A", "current", "ampere", "ampe", 1.0, 0.0 },
                    { "bar", "pressure", "bar", "bar", 100000.0, 0.0 },
                    { "cm", "length", "centimetre", "xentimét", 0.01, 0.0 },
                    { "Hz", "frequency", "hertz", "héc", 1.0, 0.0 },
                    { "K", "temperature", "kelvin", "kelvin", 1.0, 0.0 },
                    { "kHz", "frequency", "kilohertz", "kilôhéc", 1000.0, 0.0 },
                    { "kN", "force", "kilonewton", "kilôniutơn", 1000.0, 0.0 },
                    { "kPa", "pressure", "kilopascal", "kilôpascal", 1000.0, 0.0 },
                    { "L/s", "flow", "litre per second", "lít/giây", 0.001, 0.0 },
                    { "m", "length", "metre", "mét", 1.0, 0.0 },
                    { "m3/s", "flow", "cubic metre per second", "mét khối/giây", 1.0, 0.0 },
                    { "mA", "current", "milliampere", "miliampe", 0.001, 0.0 },
                    { "mm", "length", "millimetre", "milimét", 0.001, 0.0 },
                    { "MPa", "pressure", "megapascal", "mêgapascal", 1000000.0, 0.0 },
                    { "mV", "voltage", "millivolt", "milivôn", 0.001, 0.0 },
                    { "N", "force", "newton", "niutơn", 1.0, 0.0 },
                    { "Pa", "pressure", "pascal", "pascal", 1.0, 0.0 },
                    { "rad", "angle", "radian", "radian", 1.0, 0.0 },
                    { "s", "time", "second", "giây", 1.0, 0.0 },
                    { "V", "voltage", "volt", "vôn", 1.0, 0.0 }
                });

            migrationBuilder.CreateIndex(
                name: "ix_source_mapping_version_channel_id",
                schema: "core",
                table: "source_mapping_version",
                column: "channel_id");

            migrationBuilder.CreateIndex(
                name: "ix_source_mapping_version_sensor_id",
                schema: "core",
                table: "source_mapping_version",
                column: "sensor_id");

            migrationBuilder.CreateIndex(
                name: "ix_quantity_definition_canonical_unit",
                schema: "core",
                table: "quantity_definition",
                column: "canonical_unit");

            migrationBuilder.CreateIndex(
                name: "ix_measurement_point_id",
                schema: "core",
                table: "measurement",
                column: "point_id");

            migrationBuilder.CreateIndex(
                name: "ix_collector_code",
                schema: "core",
                table: "collector",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_collector_source_identity_id",
                schema: "core",
                table: "collector",
                column: "source_identity_id");

            migrationBuilder.CreateIndex(
                name: "ix_datalogger_manufacturer_model_code_serial_number",
                schema: "core",
                table: "datalogger",
                columns: new[] { "manufacturer", "model_code", "serial_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_installation_version_element_id",
                schema: "core",
                table: "installation_version",
                column: "element_id");

            migrationBuilder.CreateIndex(
                name: "ix_installation_version_point_id_effective_from",
                schema: "core",
                table: "installation_version",
                columns: new[] { "point_id", "effective_from" });

            migrationBuilder.CreateIndex(
                name: "ix_installation_version_sensor_id",
                schema: "core",
                table: "installation_version",
                column: "sensor_id");

            migrationBuilder.CreateIndex(
                name: "ix_measurement_element_sensor_id_element_code",
                schema: "core",
                table: "measurement_element",
                columns: new[] { "sensor_id", "element_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_monitoring_point_project_id_code",
                schema: "core",
                table: "monitoring_point",
                columns: new[] { "project_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_physical_channel_datalogger_id_channel_code",
                schema: "core",
                table: "physical_channel",
                columns: new[] { "datalogger_id", "channel_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_physical_sensor_manufacturer_model_code_serial_number",
                schema: "core",
                table: "physical_sensor",
                columns: new[] { "manufacturer", "model_code", "serial_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_station_project_id_code",
                schema: "core",
                table: "station",
                columns: new[] { "project_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_station_device_assignment_device_id_effective_from",
                schema: "core",
                table: "station_device_assignment",
                columns: new[] { "device_id", "effective_from" });

            migrationBuilder.CreateIndex(
                name: "ix_station_device_assignment_station_id",
                schema: "core",
                table: "station_device_assignment",
                column: "station_id");

            migrationBuilder.AddForeignKey(
                name: "fk_measurement_monitoring_point_point_id",
                schema: "core",
                table: "measurement",
                column: "point_id",
                principalSchema: "core",
                principalTable: "monitoring_point",
                principalColumn: "point_id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_quantity_definition_unit_canonical_unit",
                schema: "core",
                table: "quantity_definition",
                column: "canonical_unit",
                principalSchema: "core",
                principalTable: "unit",
                principalColumn: "code",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_source_mapping_version_physical_channel_channel_id",
                schema: "core",
                table: "source_mapping_version",
                column: "channel_id",
                principalSchema: "core",
                principalTable: "physical_channel",
                principalColumn: "channel_id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_source_mapping_version_physical_sensor_sensor_id",
                schema: "core",
                table: "source_mapping_version",
                column: "sensor_id",
                principalSchema: "core",
                principalTable: "physical_sensor",
                principalColumn: "sensor_id",
                onDelete: ReferentialAction.Restrict);

            // ICD-01 §5 + QA-06: không chồng lấn hiệu lực (chỉ xét phiên bản đang ghi nhận).
            migrationBuilder.Sql(@"
ALTER TABLE core.station_device_assignment
  ADD CONSTRAINT ex_station_device_no_overlap EXCLUDE USING gist (
    device_kind WITH =, device_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&
  ) WHERE (superseded_at IS NULL);
ALTER TABLE core.installation_version
  ADD CONSTRAINT ex_installation_sensor_no_overlap EXCLUDE USING gist (
    sensor_id WITH =,
    (COALESCE(element_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =,
    tstzrange(effective_from, effective_to, '[)') WITH &&
  ) WHERE (superseded_at IS NULL);");

            // DMD §8.2 [QA-02]; ICD-01 §3: nguồn VIA_CHANNEL bắt buộc có kênh; nguồn DIRECT không được gắn kênh giả.
            // Ánh xạ và đại lượng phải cùng dự án với nguồn (QA-12: một nguồn – một dự án).
            migrationBuilder.Sql(@"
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
  FOR EACH ROW EXECUTE FUNCTION core.kiem_measurement_cung_du_an();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TRIGGER IF EXISTS tg_measurement_cung_du_an ON core.measurement; DROP FUNCTION IF EXISTS core.kiem_measurement_cung_du_an();
DROP TRIGGER IF EXISTS tg_source_mapping_kiem ON core.source_mapping_version; DROP FUNCTION IF EXISTS core.kiem_anh_xa_nguon();
ALTER TABLE core.installation_version DROP CONSTRAINT IF EXISTS ex_installation_sensor_no_overlap;
ALTER TABLE core.station_device_assignment DROP CONSTRAINT IF EXISTS ex_station_device_no_overlap;");
            migrationBuilder.DropForeignKey(
                name: "fk_measurement_monitoring_point_point_id",
                schema: "core",
                table: "measurement");

            migrationBuilder.DropForeignKey(
                name: "fk_quantity_definition_unit_canonical_unit",
                schema: "core",
                table: "quantity_definition");

            migrationBuilder.DropForeignKey(
                name: "fk_source_mapping_version_physical_channel_channel_id",
                schema: "core",
                table: "source_mapping_version");

            migrationBuilder.DropForeignKey(
                name: "fk_source_mapping_version_physical_sensor_sensor_id",
                schema: "core",
                table: "source_mapping_version");

            migrationBuilder.DropTable(
                name: "collector",
                schema: "core");

            migrationBuilder.DropTable(
                name: "installation_version",
                schema: "core");

            migrationBuilder.DropTable(
                name: "physical_channel",
                schema: "core");

            migrationBuilder.DropTable(
                name: "station_device_assignment",
                schema: "core");

            migrationBuilder.DropTable(
                name: "unit",
                schema: "core");

            migrationBuilder.DropTable(
                name: "measurement_element",
                schema: "core");

            migrationBuilder.DropTable(
                name: "monitoring_point",
                schema: "core");

            migrationBuilder.DropTable(
                name: "datalogger",
                schema: "core");

            migrationBuilder.DropTable(
                name: "station",
                schema: "core");

            migrationBuilder.DropTable(
                name: "physical_sensor",
                schema: "core");

            migrationBuilder.DropIndex(
                name: "ix_source_mapping_version_channel_id",
                schema: "core",
                table: "source_mapping_version");

            migrationBuilder.DropIndex(
                name: "ix_source_mapping_version_sensor_id",
                schema: "core",
                table: "source_mapping_version");

            migrationBuilder.DropIndex(
                name: "ix_quantity_definition_canonical_unit",
                schema: "core",
                table: "quantity_definition");

            migrationBuilder.DropIndex(
                name: "ix_measurement_point_id",
                schema: "core",
                table: "measurement");
        }
    }
}
