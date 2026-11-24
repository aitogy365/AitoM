using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MNT_001_BaoTri : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "mnt");

            migrationBuilder.CreateTable(
                name: "evidence",
                schema: "mnt",
                columns: table => new
                {
                    evidence_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    file_name = table.Column<string>(type: "text", nullable: false),
                    content_type = table.Column<string>(type: "text", nullable: false),
                    size = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<string>(type: "text", nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    captured_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    uploaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    uploaded_by = table.Column<string>(type: "text", nullable: false),
                    note = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_evidence", x => x.evidence_id);
                });

            migrationBuilder.CreateTable(
                name: "plan",
                schema: "mnt",
                columns: table => new
                {
                    plan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_kind = table.Column<string>(type: "text", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_label = table.Column<string>(type: "text", nullable: false),
                    category = table.Column<string>(type: "text", nullable: false),
                    interval_days = table.Column<int>(type: "integer", nullable: false),
                    interval_source = table.Column<string>(type: "text", nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    last_completed = table.Column<DateOnly>(type: "date", nullable: true),
                    assignee = table.Column<string>(type: "text", nullable: true),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_plan", x => x.plan_id);
                    table.CheckConstraint("ck_plan_interval", "interval_days BETWEEN 1 AND 3660");
                });

            migrationBuilder.CreateTable(
                name: "work_order",
                schema: "mnt",
                columns: table => new
                {
                    work_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    target_kind = table.Column<string>(type: "text", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_label = table.Column<string>(type: "text", nullable: false),
                    target_serial = table.Column<string>(type: "text", nullable: true),
                    point_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_kind = table.Column<string>(type: "text", nullable: true),
                    source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    plan_id = table.Column<Guid>(type: "uuid", nullable: true),
                    idempotency_key = table.Column<string>(type: "text", nullable: false),
                    category = table.Column<string>(type: "text", nullable: false),
                    priority = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    actual_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    actual_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    assignee = table.Column<string>(type: "text", nullable: true),
                    actions = table.Column<string>(type: "text", nullable: true),
                    result = table.Column<string>(type: "text", nullable: true),
                    cancel_reason = table.Column<string>(type: "text", nullable: true),
                    before = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    after = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    checklist = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    impact = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    return_to_service = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    firmware_before = table.Column<string>(type: "text", nullable: true),
                    firmware_after = table.Column<string>(type: "text", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_work_order", x => x.work_order_id);
                    table.CheckConstraint("ck_wo_status", "status IN ('CAN_THUC_HIEN','DANG_THUC_HIEN','HOAN_THANH','DA_HUY')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_evidence_work_order_id",
                schema: "mnt",
                table: "evidence",
                column: "work_order_id");

            migrationBuilder.CreateIndex(
                name: "ix_plan_project_id",
                schema: "mnt",
                table: "plan",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_work_order_project_id_code",
                schema: "mnt",
                table: "work_order",
                columns: new[] { "project_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_work_order_project_id_idempotency_key",
                schema: "mnt",
                table: "work_order",
                columns: new[] { "project_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_work_order_project_id_status_due_at",
                schema: "mnt",
                table: "work_order",
                columns: new[] { "project_id", "status", "due_at" });

            migrationBuilder.CreateIndex(
                name: "ix_work_order_target_id",
                schema: "mnt",
                table: "work_order",
                column: "target_id");

            // Quyền tối thiểu – không DELETE (không xóa cứng phiếu/bằng chứng, REQ-MNT-034)
            migrationBuilder.Sql(@"
DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
    GRANT USAGE ON SCHEMA mnt TO aito_app;
    GRANT SELECT, INSERT, UPDATE ON mnt.plan, mnt.work_order TO aito_app;
    GRANT SELECT, INSERT ON mnt.evidence TO aito_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "evidence",
                schema: "mnt");

            migrationBuilder.DropTable(
                name: "plan",
                schema: "mnt");

            migrationBuilder.DropTable(
                name: "work_order",
                schema: "mnt");
        }
    }
}
