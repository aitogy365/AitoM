using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PROJECT_001_ThietLapDuAn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "address",
                schema: "core",
                table: "project",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "description",
                schema: "core",
                table: "project",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "latitude",
                schema: "core",
                table: "project",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "longitude",
                schema: "core",
                table: "project",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "measure_interval_seconds",
                schema: "core",
                table: "project",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "address",
                schema: "core",
                table: "project");

            migrationBuilder.DropColumn(
                name: "description",
                schema: "core",
                table: "project");

            migrationBuilder.DropColumn(
                name: "latitude",
                schema: "core",
                table: "project");

            migrationBuilder.DropColumn(
                name: "longitude",
                schema: "core",
                table: "project");

            migrationBuilder.DropColumn(
                name: "measure_interval_seconds",
                schema: "core",
                table: "project");
        }
    }
}
