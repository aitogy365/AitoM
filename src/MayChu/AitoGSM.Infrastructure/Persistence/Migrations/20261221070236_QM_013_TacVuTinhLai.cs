using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoGSM.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class QM_013_TacVuTinhLai : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "recalc_job",
                schema: "eng",
                columns: table => new
                {
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    formula_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_time = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    to_time = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    chunk_count = table.Column<int>(type: "integer", nullable: false),
                    chunk_done = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    requested_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    heartbeat_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    worker_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    failures = table.Column<int>(type: "integer", nullable: false),
                    skipped_chunks = table.Column<int>(type: "integer", nullable: false),
                    error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_recalc_job", x => x.job_id);
                    table.CheckConstraint("ck_recalc_job_chunks", "chunk_done >= 0 AND chunk_done <= chunk_count");
                    table.CheckConstraint("ck_recalc_job_range", "to_time > from_time");
                    table.CheckConstraint("ck_recalc_job_status", "status IN ('QUEUED','RUNNING','DONE','FAILED')");
                    table.ForeignKey(
                        name: "fk_recalc_job_formula_version_formula_id",
                        column: x => x.formula_id,
                        principalSchema: "eng",
                        principalTable: "formula_version",
                        principalColumn: "formula_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_recalc_job_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_recalc_job_formula_id",
                schema: "eng",
                table: "recalc_job",
                column: "formula_id");

            migrationBuilder.CreateIndex(
                name: "ix_recalc_job_project_id_created_at",
                schema: "eng",
                table: "recalc_job",
                columns: new[] { "project_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_recalc_job_status_next_attempt_at",
                schema: "eng",
                table: "recalc_job",
                columns: new[] { "status", "next_attempt_at" });

            // Schema eng không có ALTER DEFAULT PRIVILEGES cho aito_app (như alm/geo/ana) → cấp quyền tường minh.
            // Không cấp DELETE: tác vụ là nhật ký vận hành; xóa theo công thức/dự án do khóa ngoại CASCADE (chạy với quyền chủ bảng).
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
                    GRANT USAGE ON SCHEMA eng TO aito_app;
                    GRANT SELECT, INSERT, UPDATE ON eng.recalc_job TO aito_app;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "recalc_job",
                schema: "eng");
        }
    }
}
