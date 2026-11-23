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
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    preferred_language = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    security_stamp = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_account", x => x.account_id);
                    table.CheckConstraint("ck_account_customer_role", "(role = 'CUSTOMER_VIEWER') = (customer_id IS NOT NULL)");
                    table.CheckConstraint("ck_account_email_lower", "email = lower(email)");
                    table.CheckConstraint("ck_account_role", "role IN ('AITOGY_ADMIN','CUSTOMER_VIEWER')");
                    table.ForeignKey(
                        name: "fk_account_customer_customer_id",
                        column: x => x.customer_id,
                        principalSchema: "core",
                        principalTable: "customer",
                        principalColumn: "customer_id",
                        onDelete: ReferentialAction.Restrict);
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
                name: "ix_account_customer_id",
                schema: "auth",
                table: "account",
                column: "customer_id");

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

            // Quyết định chủ dự án 23/11/2026 (HN-08): chỉ 2 loại quyền. Cấp quyền dự án CHỈ cho CUSTOMER_VIEWER
            // và CHỈ dự án thuộc chính khách hàng của tài khoản (cách ly khách hàng – MIA-19, QA-12).
            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION auth.kiem_cap_quyen() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE v_role text; v_acc_customer uuid; v_proj_customer uuid;
BEGIN
  SELECT role, customer_id INTO v_role, v_acc_customer FROM auth.account WHERE account_id = NEW.account_id;
  SELECT customer_id INTO v_proj_customer FROM core.project WHERE project_id = NEW.project_id;
  IF v_role IS DISTINCT FROM 'CUSTOMER_VIEWER' THEN
    RAISE EXCEPTION 'Chi cap quyen du an cho tai khoan khach hang' USING ERRCODE = 'check_violation';
  END IF;
  IF v_acc_customer IS DISTINCT FROM v_proj_customer THEN
    RAISE EXCEPTION 'Du an khong thuoc khach hang cua tai khoan' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_project_grant_kiem BEFORE INSERT OR UPDATE OF account_id, project_id ON auth.project_grant
  FOR EACH ROW EXECUTE FUNCTION auth.kiem_cap_quyen();");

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
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS tg_audit_chi_ghi_them ON ops.audit_event; DROP FUNCTION IF EXISTS ops.chan_sua_kiem_toan(); DROP TRIGGER IF EXISTS tg_project_grant_kiem ON auth.project_grant; DROP FUNCTION IF EXISTS auth.kiem_cap_quyen(); ALTER TABLE auth.project_grant DROP CONSTRAINT IF EXISTS ex_project_grant_no_overlap;");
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
