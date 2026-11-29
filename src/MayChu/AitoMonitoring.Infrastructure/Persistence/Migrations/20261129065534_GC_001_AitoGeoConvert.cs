using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GC_001_AitoGeoConvert : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "gc");

            migrationBuilder.CreateTable(
                name: "file",
                schema: "gc",
                columns: table => new
                {
                    file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    original_name = table.Column<string>(type: "text", nullable: false),
                    relative_dir = table.Column<string>(type: "text", nullable: true),
                    format = table.Column<string>(type: "text", nullable: false),
                    byte_size = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<string>(type: "text", nullable: false),
                    mime_detected = table.Column<string>(type: "text", nullable: true),
                    upload_status = table.Column<string>(type: "text", nullable: false),
                    storage_key = table.Column<string>(type: "text", nullable: false),
                    chunk_size = table.Column<int>(type: "integer", nullable: false),
                    part_count = table.Column<int>(type: "integer", nullable: false),
                    parts_received = table.Column<string>(type: "text", nullable: false),
                    metadata = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    reject_reason = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_file", x => x.file_id);
                    table.CheckConstraint("ck_gc_file_status", "upload_status IN ('UPLOADING','UPLOADED','REJECTED','EXPIRED')");
                    table.ForeignKey(
                        name: "fk_file_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "job",
                schema: "gc",
                columns: table => new
                {
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<string>(type: "text", nullable: false),
                    file_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    spec = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    stage = table.Column<string>(type: "text", nullable: true),
                    progress = table.Column<double>(type: "double precision", nullable: false),
                    progress_note = table.Column<string>(type: "text", nullable: true),
                    counts = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    warnings = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    errors = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    result_assets = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    verification = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    confirmations = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    cancel_requested = table.Column<bool>(type: "boolean", nullable: false),
                    attempt = table.Column<int>(type: "integer", nullable: false),
                    worker_id = table.Column<string>(type: "text", nullable: true),
                    heartbeat_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_job1", x => x.job_id);
                    table.CheckConstraint("ck_gc_job_status", "status IN ('UPLOADING','UPLOADED','INSPECTING','NEEDS_CONFIRMATION','READY','QUEUED','RUNNING','VERIFYING','COMPLETED','COMPLETED_WITH_WARNINGS','FAILED','CANCELLED')");
                    table.ForeignKey(
                        name: "fk_job_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_file_expires_at",
                schema: "gc",
                table: "file",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_file_project_id_created_at",
                schema: "gc",
                table: "file",
                columns: new[] { "project_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_job_project_id_owner_id_idempotency_key",
                schema: "gc",
                table: "job",
                columns: new[] { "project_id", "owner_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_job_status_created_at1",
                schema: "gc",
                table: "job",
                columns: new[] { "status", "created_at" });

            // Quyền ứng dụng: đọc/ghi/cập nhật (không DELETE – dòng hết hạn giữ làm nhật ký, chỉ tệp bị xóa)
            migrationBuilder.Sql("""
DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
    GRANT USAGE ON SCHEMA gc TO aito_app;
    GRANT SELECT, INSERT, UPDATE ON ALL TABLES IN SCHEMA gc TO aito_app;
  END IF;
END $$;
""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "file",
                schema: "gc");

            migrationBuilder.DropTable(
                name: "job",
                schema: "gc");
        }
    }
}
