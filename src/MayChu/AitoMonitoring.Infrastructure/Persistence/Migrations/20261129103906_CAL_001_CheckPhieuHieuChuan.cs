using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CAL_001_CheckPhieuHieuChuan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "calibration_check",
                schema: "eng",
                columns: table => new
                {
                    check_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    point_id = table.Column<Guid>(type: "uuid", nullable: false),
                    signal_code = table.Column<string>(type: "text", nullable: false),
                    method = table.Column<string>(type: "text", nullable: false),
                    coefficients = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    reading_unit = table.Column<string>(type: "text", nullable: false),
                    basis = table.Column<string>(type: "text", nullable: false),
                    factory_zero = table.Column<double>(type: "double precision", nullable: true),
                    rows = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    verdict = table.Column<string>(type: "text", nullable: false),
                    max_diff_pct_fs = table.Column<double>(type: "double precision", nullable: true),
                    diagnosis = table.Column<string>(type: "text", nullable: true),
                    skip_reason = table.Column<string>(type: "text", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_calibration_check", x => x.check_id);
                    table.CheckConstraint("ck_calibration_check_verdict", "verdict IN ('PASS','WARN','FAIL','SKIPPED')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_calibration_check_project_id_point_id_signal_code_at",
                schema: "eng",
                table: "calibration_check",
                columns: new[] { "project_id", "point_id", "signal_code", "at" });

            migrationBuilder.Sql("""
DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
    GRANT SELECT, INSERT ON eng.calibration_check TO aito_app;
  END IF;
END $$;
""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "calibration_check",
                schema: "eng");
        }
    }
}
