using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoGSM.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WEB_002_ThuDenGmail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "thu_den",
                schema: "crm",
                columns: table => new
                {
                    thu_den_id = table.Column<Guid>(type: "uuid", nullable: false),
                    gmail_message_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    gmail_thread_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    from_address = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    from_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    body_text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    has_attachments = table.Column<bool>(type: "boolean", nullable: false),
                    fetched_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_thu_den", x => x.thu_den_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_thu_den_gmail_message_id",
                schema: "crm",
                table: "thu_den",
                column: "gmail_message_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_thu_den_received_at",
                schema: "crm",
                table: "thu_den",
                column: "received_at");

            // Schema crm không có quyền mặc định cho aito_app: chỉ ghi thư mới và đọc (không UPDATE/DELETE – thư nhận được giữ nguyên, C1).
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
                    GRANT USAGE ON SCHEMA crm TO aito_app;
                    GRANT SELECT, INSERT ON crm.thu_den TO aito_app;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "thu_den",
                schema: "crm");
        }
    }
}
