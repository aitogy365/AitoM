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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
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
