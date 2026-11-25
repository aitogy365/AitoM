using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MAY_001_MayThuThapTuDangKy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "edge_machine",
                schema: "ops",
                columns: table => new
                {
                    machine_id = table.Column<Guid>(type: "uuid", nullable: false),
                    secret_hash = table.Column<string>(type: "text", nullable: false),
                    hostname = table.Column<string>(type: "text", nullable: false),
                    collector_version = table.Column<string>(type: "text", nullable: true),
                    first_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    snapshot = table.Column<JsonDocument>(type: "jsonb", nullable: true),
                    source_identity_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_edge_machine", x => x.machine_id);
                    table.ForeignKey(
                        name: "fk_edge_machine_source_identity_source_identity_id",
                        column: x => x.source_identity_id,
                        principalSchema: "core",
                        principalTable: "source_identity",
                        principalColumn: "source_identity_id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_edge_machine_secret_hash",
                schema: "ops",
                table: "edge_machine",
                column: "secret_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_edge_machine_source_identity_id",
                schema: "ops",
                table: "edge_machine",
                column: "source_identity_id");
            // Vai trò ứng dụng (chỉ có trên VPS): máy tự đăng ký – đọc/ghi, không xóa.
            migrationBuilder.Sql(@"
DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
    GRANT SELECT, INSERT, UPDATE ON ops.edge_machine TO aito_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "edge_machine",
                schema: "ops");
        }
    }
}
