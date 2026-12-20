using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoGSM.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GD6_001_KhopHoSoV3 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<JsonDocument>(
                name: "escalation",
                schema: "alm",
                table: "threshold_rule",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "checked_at",
                schema: "core",
                table: "report_draft",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "checked_by",
                schema: "core",
                table: "report_draft",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "analysis_conclusion",
                schema: "ana",
                columns: table => new
                {
                    conclusion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    measurement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    classification = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    suggested_text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    chosen_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    chosen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_analysis_conclusion", x => x.conclusion_id);
                    table.CheckConstraint("ck_conclusion_class", "classification IN ('LOI_THIET_BI','DAO_DONG_BINH_THUONG','CAN_XAC_MINH','UNG_XU_THAT')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_analysis_conclusion_project_id_chosen_at",
                schema: "ana",
                table: "analysis_conclusion",
                columns: new[] { "project_id", "chosen_at" });

            migrationBuilder.CreateIndex(
                name: "ix_analysis_conclusion_run_id_chosen_at",
                schema: "ana",
                table: "analysis_conclusion",
                columns: new[] { "run_id", "chosen_at" });

            // Schema ana không có quyền mặc định cho aito_app (như ANA_001) – bảng kết luận chỉ ghi thêm, không sửa/xóa
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
                    GRANT SELECT, INSERT ON ana.analysis_conclusion TO aito_app;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "analysis_conclusion",
                schema: "ana");

            migrationBuilder.DropColumn(
                name: "escalation",
                schema: "alm",
                table: "threshold_rule");

            migrationBuilder.DropColumn(
                name: "checked_at",
                schema: "core",
                table: "report_draft");

            migrationBuilder.DropColumn(
                name: "checked_by",
                schema: "core",
                table: "report_draft");
        }
    }
}
