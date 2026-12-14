using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GATEWAY_001 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_trash_kind",
                schema: "ops",
                table: "trash_item");

            migrationBuilder.DropCheckConstraint(
                name: "ck_datalogger_transport",
                schema: "core",
                table: "datalogger");

            migrationBuilder.CreateTable(
                name: "gateway",
                schema: "core",
                columns: table => new
                {
                    gateway_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    model = table.Column<string>(type: "text", nullable: false),
                    station_code = table.Column<string>(type: "text", nullable: false),
                    source_identity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    config = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    config_version = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_network = table.Column<string>(type: "text", nullable: true),
                    last_transport = table.Column<string>(type: "text", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gateway", x => x.gateway_id);
                    table.CheckConstraint("ck_gateway_status", "status IN ('active','disabled')");
                    table.ForeignKey(
                        name: "fk_gateway_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_gateway_source_identity_source_identity_id",
                        column: x => x.source_identity_id,
                        principalSchema: "core",
                        principalTable: "source_identity",
                        principalColumn: "source_identity_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "gateway_sequence",
                schema: "ops",
                columns: table => new
                {
                    gateway_id = table.Column<Guid>(type: "uuid", nullable: false),
                    boot_id = table.Column<string>(type: "text", nullable: false),
                    last_sequence = table.Column<long>(type: "bigint", nullable: false),
                    last_message_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gateway_sequence", x => new { x.gateway_id, x.boot_id });
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_trash_kind",
                schema: "ops",
                table: "trash_item",
                sql: "kind IN ('CUSTOMER','PROJECT','ACCOUNT','DATALOGGER','SENSOR','CHANNEL','GATEWAY','WORK_ORDER','MAINTENANCE_PLAN','ANALYSIS_RUN')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_datalogger_transport",
                schema: "core",
                table: "datalogger",
                sql: "transport IS NULL OR transport IN ('RS485','MODBUS_TCP','TCP_PUSH','SFTP_FILE','HTTP_PUSH','MQTT','WECON')");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_project_id_code",
                schema: "core",
                table: "gateway",
                columns: new[] { "project_id", "code" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_gateway_source_identity_id",
                schema: "core",
                table: "gateway",
                column: "source_identity_id");
            // Vai trò ứng dụng (chỉ có trên VPS): bảng gateway mới – đọc/ghi; xóa chỉ khi Xóa vĩnh viễn gateway trong Thùng rác.
            migrationBuilder.Sql(@"
DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON core.gateway TO aito_app;
    GRANT SELECT, INSERT, UPDATE, DELETE ON ops.gateway_sequence TO aito_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gateway",
                schema: "core");

            migrationBuilder.DropTable(
                name: "gateway_sequence",
                schema: "ops");

            migrationBuilder.DropCheckConstraint(
                name: "ck_trash_kind",
                schema: "ops",
                table: "trash_item");

            migrationBuilder.DropCheckConstraint(
                name: "ck_datalogger_transport",
                schema: "core",
                table: "datalogger");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trash_kind",
                schema: "ops",
                table: "trash_item",
                sql: "kind IN ('CUSTOMER','PROJECT','ACCOUNT','DATALOGGER','SENSOR','CHANNEL','WORK_ORDER','MAINTENANCE_PLAN','ANALYSIS_RUN')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_datalogger_transport",
                schema: "core",
                table: "datalogger",
                sql: "transport IS NULL OR transport IN ('RS485','MODBUS_TCP','TCP_PUSH','SFTP_FILE','HTTP_PUSH','MQTT')");
        }
    }
}
