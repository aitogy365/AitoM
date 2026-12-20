using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoGSM.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WEB_001_KhachLienHe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "crm");

            migrationBuilder.CreateTable(
                name: "lead",
                schema: "crm",
                columns: table => new
                {
                    lead_id = table.Column<Guid>(type: "uuid", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    full_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    organization = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    need = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    project = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    preferred_time = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    consent = table.Column<bool>(type: "boolean", nullable: false),
                    file_original_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    file_stored_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    file_type = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    file_size = table.Column<long>(type: "bigint", nullable: true),
                    utm_source = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    utm_medium = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    utm_campaign = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    utm_content = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    source_page = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    email_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    telegram_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    notify_error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lead", x => x.lead_id);
                    table.CheckConstraint("ck_crm_lead_consent", "consent");
                    table.CheckConstraint("ck_crm_lead_file_type", "file_type IS NULL OR file_type IN ('xlsx','pdf','png','jpg')");
                    table.CheckConstraint("ck_crm_lead_need", "need IN ('trinh-dien','bao-gia','thiet-bi','khac')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_lead_received_at",
                schema: "crm",
                table: "lead",
                column: "received_at");

            // Schema crm mới – không có quyền mặc định cho aito_app (như alm/geo/ana): tiếp nhận ghi + cập nhật trạng thái gửi; không DELETE (C1: giữ hồ sơ).
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
                    GRANT USAGE ON SCHEMA crm TO aito_app;
                    GRANT SELECT, INSERT, UPDATE ON crm.lead TO aito_app;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lead",
                schema: "crm");
        }
    }
}
