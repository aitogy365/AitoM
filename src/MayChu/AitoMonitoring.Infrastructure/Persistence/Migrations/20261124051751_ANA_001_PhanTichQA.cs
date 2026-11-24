using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ANA_001_PhanTichQA : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "ana");

            migrationBuilder.CreateTable(
                name: "analysis_run",
                schema: "ana",
                columns: table => new
                {
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    measurement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    data_cutoff = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    method_version = table.Column<string>(type: "text", nullable: false),
                    @params = table.Column<JsonDocument>(name: "params", type: "jsonb", nullable: false),
                    input_fingerprint = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    result = table.Column<JsonDocument>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_analysis_run", x => x.run_id);
                });

            migrationBuilder.CreateTable(
                name: "anomaly_case",
                schema: "ana",
                columns: table => new
                {
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    measurement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    onset_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    end_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    magnitude = table.Column<double>(type: "double precision", nullable: true),
                    method = table.Column<string>(type: "text", nullable: false),
                    confidence = table.Column<string>(type: "text", nullable: false),
                    detail = table.Column<JsonDocument>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_anomaly_case", x => x.case_id);
                });

            migrationBuilder.CreateTable(
                name: "anomaly_review",
                schema: "ana",
                columns: table => new
                {
                    review_id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    classification = table.Column<string>(type: "text", nullable: false),
                    evidence = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    reviewed_by = table.Column<string>(type: "text", nullable: false),
                    reviewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_anomaly_review", x => x.review_id);
                    table.CheckConstraint("ck_review_class", "classification IN ('CAN_XAC_MINH','LOI_THIET_BI','DAO_DONG_BINH_THUONG','UNG_XU_THAT_GIAI_THICH_DUOC','UNG_XU_THAT_CHUA_GIAI_THICH_DUOC')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_analysis_run_measurement_id_created_at",
                schema: "ana",
                table: "analysis_run",
                columns: new[] { "measurement_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_analysis_run_project_id_input_fingerprint",
                schema: "ana",
                table: "analysis_run",
                columns: new[] { "project_id", "input_fingerprint" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_anomaly_case_project_id_onset_at",
                schema: "ana",
                table: "anomaly_case",
                columns: new[] { "project_id", "onset_at" });

            migrationBuilder.CreateIndex(
                name: "ix_anomaly_case_run_id",
                schema: "ana",
                table: "anomaly_case",
                column: "run_id");

            migrationBuilder.CreateIndex(
                name: "ix_anomaly_review_case_id_reviewed_at",
                schema: "ana",
                table: "anomaly_review",
                columns: new[] { "case_id", "reviewed_at" });

            migrationBuilder.Sql(@"
DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
    GRANT USAGE ON SCHEMA ana TO aito_app;
    GRANT SELECT, INSERT ON ana.analysis_run, ana.anomaly_case, ana.anomaly_review TO aito_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "analysis_run",
                schema: "ana");

            migrationBuilder.DropTable(
                name: "anomaly_case",
                schema: "ana");

            migrationBuilder.DropTable(
                name: "anomaly_review",
                schema: "ana");
        }
    }
}
