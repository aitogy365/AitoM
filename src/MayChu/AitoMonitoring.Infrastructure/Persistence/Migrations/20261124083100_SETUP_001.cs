using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SETUP_001 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "element_id",
                schema: "eng",
                table: "zero_reading",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "range_max",
                schema: "core",
                table: "physical_sensor",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "range_min",
                schema: "core",
                table: "physical_sensor",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "range_unit",
                schema: "core",
                table: "physical_sensor",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sensor_type_code",
                schema: "core",
                table: "physical_sensor",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "element_id",
                schema: "eng",
                table: "formula_version",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "element_id",
                schema: "eng",
                table: "calibration_version",
                type: "uuid",
                nullable: true);
            // Cảm biến nhiều tín hiệu (trục A/B, điểm P1…): mỗi tín hiệu một bộ hệ số/zero cùng lúc → chống chồng lấn theo (serial, tín hiệu).
            // Chỉ đổi ràng buộc, không đụng dữ liệu; dữ liệu cũ element_id = NULL nên điều kiện cũ vẫn giữ nguyên.
            migrationBuilder.Sql(@"
ALTER TABLE eng.calibration_version DROP CONSTRAINT IF EXISTS ex_calibration_approved_no_overlap;
ALTER TABLE eng.calibration_version ADD CONSTRAINT ex_calibration_approved_no_overlap EXCLUDE USING gist (
  sensor_id WITH =, (COALESCE(element_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&)
  WHERE (status = 'APPROVED' AND superseded_at IS NULL);
ALTER TABLE eng.zero_reading DROP CONSTRAINT IF EXISTS ex_zero_approved_no_overlap;
ALTER TABLE eng.zero_reading ADD CONSTRAINT ex_zero_approved_no_overlap EXCLUDE USING gist (
  sensor_id WITH =, (COALESCE(element_id, '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&)
  WHERE (status = 'APPROVED' AND superseded_at IS NULL);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
ALTER TABLE eng.calibration_version DROP CONSTRAINT IF EXISTS ex_calibration_approved_no_overlap;
ALTER TABLE eng.calibration_version ADD CONSTRAINT ex_calibration_approved_no_overlap EXCLUDE USING gist (
  sensor_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&) WHERE (status = 'APPROVED' AND superseded_at IS NULL);
ALTER TABLE eng.zero_reading DROP CONSTRAINT IF EXISTS ex_zero_approved_no_overlap;
ALTER TABLE eng.zero_reading ADD CONSTRAINT ex_zero_approved_no_overlap EXCLUDE USING gist (
  sensor_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&) WHERE (status = 'APPROVED' AND superseded_at IS NULL);");

            migrationBuilder.DropColumn(
                name: "element_id",
                schema: "eng",
                table: "zero_reading");

            migrationBuilder.DropColumn(
                name: "range_max",
                schema: "core",
                table: "physical_sensor");

            migrationBuilder.DropColumn(
                name: "range_min",
                schema: "core",
                table: "physical_sensor");

            migrationBuilder.DropColumn(
                name: "range_unit",
                schema: "core",
                table: "physical_sensor");

            migrationBuilder.DropColumn(
                name: "sensor_type_code",
                schema: "core",
                table: "physical_sensor");

            migrationBuilder.DropColumn(
                name: "element_id",
                schema: "eng",
                table: "formula_version");

            migrationBuilder.DropColumn(
                name: "element_id",
                schema: "eng",
                table: "calibration_version");
        }
    }
}
