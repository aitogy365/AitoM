using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class G1_003_TaiKhoanPhanQuyen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "auth");

            migrationBuilder.EnsureSchema(
                name: "ops");

            migrationBuilder.CreateTable(
                name: "account",
                schema: "auth",
                columns: table => new
                {
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "text", nullable: false),
                    display_name = table.Column<string>(type: "text", nullable: false),
                    password_hash = table.Column<string>(type: "text", nullable: false),
                    role = table.Column<string>(type: "text", nullable: false),
                    is_system_admin = table.Column<bool>(type: "boolean", nullable: false),
                    preferred_language = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    security_stamp = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_account", x => x.account_id);
                    table.CheckConstraint("ck_account_email_lower", "email = lower(email)");
                    table.CheckConstraint("ck_account_role", "role IN ('AITOGY_ADMIN','CUSTOMER_VIEWER')");
                    table.CheckConstraint("ck_account_sysadmin_role", "NOT is_system_admin OR role = 'AITOGY_ADMIN'");
                });

            migrationBuilder.CreateTable(
                name: "audit_event",
                schema: "ops",
                columns: table => new
                {
                    audit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor = table.Column<string>(type: "text", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    target_kind = table.Column<string>(type: "text", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: true),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    detail = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    correlation_id = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_event", x => x.audit_id);
                });

            migrationBuilder.CreateTable(
                name: "project_grant",
                schema: "auth",
                columns: table => new
                {
                    grant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    capabilities = table.Column<string[]>(type: "text[]", nullable: false),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    granted_by = table.Column<string>(type: "text", nullable: false),
                    change_reason = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project_grant", x => x.grant_id);
                    table.CheckConstraint("ck_grant_has_read", "'project:read' = ANY (capabilities)");
                    table.CheckConstraint("ck_grant_interval", "effective_to IS NULL OR effective_to > effective_from");
                    table.ForeignKey(
                        name: "fk_project_grant_account_account_id",
                        column: x => x.account_id,
                        principalSchema: "auth",
                        principalTable: "account",
                        principalColumn: "account_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_project_grant_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_account_email",
                schema: "auth",
                table: "account",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_audit_event_project_id_at",
                schema: "ops",
                table: "audit_event",
                columns: new[] { "project_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_project_grant_account_id_project_id",
                schema: "auth",
                table: "project_grant",
                columns: new[] { "account_id", "project_id" });

            migrationBuilder.CreateIndex(
                name: "ix_project_grant_project_id",
                schema: "auth",
                table: "project_grant",
                column: "project_id");

            // QA-06: một tài khoản – một dự án không có hai lần cấp quyền chồng thời gian (phiên bản đang ghi nhận).
            migrationBuilder.Sql(@"
ALTER TABLE auth.project_grant
  ADD CONSTRAINT ex_project_grant_no_overlap EXCLUDE USING gist (
    account_id WITH =, project_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&
  ) WHERE (superseded_at IS NULL);");

            // ICD-08 §3; DMD-36: nhật ký kiểm toán chỉ ghi thêm – chặn UPDATE/DELETE ở CSDL.
            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION ops.chan_sua_kiem_toan() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'Nhat ky kiem toan chi ghi them' USING ERRCODE = 'integrity_constraint_violation';
END $$;
CREATE TRIGGER tg_audit_chi_ghi_them BEFORE UPDATE OR DELETE ON ops.audit_event
  FOR EACH ROW EXECUTE FUNCTION ops.chan_sua_kiem_toan();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS tg_audit_chi_ghi_them ON ops.audit_event; DROP FUNCTION IF EXISTS ops.chan_sua_kiem_toan(); ALTER TABLE auth.project_grant DROP CONSTRAINT IF EXISTS ex_project_grant_no_overlap;");
            migrationBuilder.DropTable(
                name: "audit_event",
                schema: "ops");

            migrationBuilder.DropTable(
                name: "project_grant",
                schema: "auth");

            migrationBuilder.DropTable(
                name: "account",
                schema: "auth");
        }
    }
}
