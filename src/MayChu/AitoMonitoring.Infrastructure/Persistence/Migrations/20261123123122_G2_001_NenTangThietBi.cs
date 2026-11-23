using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class G2_001_NenTangThietBi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "clock_timezone",
                schema: "core",
                table: "datalogger",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<JsonDocument>(
                name: "connection_config",
                schema: "core",
                table: "datalogger",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "profile_code",
                schema: "core",
                table: "datalogger",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "transport",
                schema: "core",
                table: "datalogger",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "collector_health",
                schema: "ops",
                columns: table => new
                {
                    source_identity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    collector_version = table.Column<string>(type: "text", nullable: true),
                    snapshot = table.Column<JsonDocument>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_collector_health", x => x.source_identity_id);
                    table.ForeignKey(
                        name: "fk_collector_health_source_identity_source_identity_id",
                        column: x => x.source_identity_id,
                        principalSchema: "core",
                        principalTable: "source_identity",
                        principalColumn: "source_identity_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "device_profile",
                schema: "core",
                columns: table => new
                {
                    code = table.Column<string>(type: "text", nullable: false),
                    manufacturer = table.Column<string>(type: "text", nullable: false),
                    model_code = table.Column<string>(type: "text", nullable: false),
                    interface_type = table.Column<string>(type: "text", nullable: false),
                    spec_version = table.Column<string>(type: "text", nullable: false),
                    clock_policy = table.Column<string>(type: "text", nullable: false),
                    min_cycle_seconds = table.Column<int>(type: "integer", nullable: true),
                    approval_status = table.Column<string>(type: "text", nullable: false),
                    source_doc = table.Column<string>(type: "text", nullable: false),
                    notes = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("ak_device_profiles_code", x => x.code);
                    table.CheckConstraint("ck_device_profile_approval", "approval_status IN ('APPROVED','BLOCKED_VENDOR_SPEC','DRAFT')");
                    table.CheckConstraint("ck_device_profile_clock", "clock_policy IN ('SOURCE_CLOCK','EDGE_ASSIGNED')");
                });

            migrationBuilder.CreateTable(
                name: "edge_diagnostic",
                schema: "ops",
                columns: table => new
                {
                    diagnostic_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_identity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    device_serial = table.Column<string>(type: "text", nullable: true),
                    detail = table.Column<JsonDocument>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_edge_diagnostic", x => x.diagnostic_id);
                    table.ForeignKey(
                        name: "fk_edge_diagnostic_source_identity_source_identity_id",
                        column: x => x.source_identity_id,
                        principalSchema: "core",
                        principalTable: "source_identity",
                        principalColumn: "source_identity_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "raw_artifact",
                schema: "ingest",
                columns: table => new
                {
                    artifact_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_identity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sha256 = table.Column<string>(type: "text", nullable: false),
                    size_bytes = table.Column<int>(type: "integer", nullable: false),
                    content_type = table.Column<string>(type: "text", nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    adapter = table.Column<string>(type: "text", nullable: false),
                    parser_version = table.Column<string>(type: "text", nullable: false),
                    device_serial = table.Column<string>(type: "text", nullable: true),
                    captured_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    parse_status = table.Column<string>(type: "text", nullable: false),
                    parse_note = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_raw_artifact", x => x.artifact_id);
                    table.CheckConstraint("ck_raw_artifact_sha", "sha256 ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_raw_artifact_status", "parse_status IN ('PARSED','QUARANTINED','REJECTED','PENDING_PROFILE')");
                    table.ForeignKey(
                        name: "fk_raw_artifact_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_raw_artifact_source_identity_source_identity_id",
                        column: x => x.source_identity_id,
                        principalSchema: "core",
                        principalTable: "source_identity",
                        principalColumn: "source_identity_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "unregistered_device",
                schema: "ingest",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_identity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    manufacturer = table.Column<string>(type: "text", nullable: false),
                    serial_number = table.Column<string>(type: "text", nullable: false),
                    first_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    seen_count = table.Column<long>(type: "bigint", nullable: false),
                    last_artifact_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_unregistered_device", x => x.id);
                    table.ForeignKey(
                        name: "fk_unregistered_device_source_identity_source_identity_id",
                        column: x => x.source_identity_id,
                        principalSchema: "core",
                        principalTable: "source_identity",
                        principalColumn: "source_identity_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "core",
                table: "device_profile",
                columns: new[] { "code", "approval_status", "clock_policy", "interface_type", "manufacturer", "min_cycle_seconds", "model_code", "notes", "source_doc", "spec_version" },
                values: new object[,]
                {
                    { "GEOSITER_OGMIX2026_R03", "BLOCKED_VENDOR_SPEC", "SOURCE_CLOCK", "TCP_PUSH", "Geositer", null, "OG-MIX2026", "Thiếu phụ lục opcode/checksum/mẫu hex (GEO-R03-ICD-11).", "AitoMonitoring_GEOSITER_R03_SRS_ICD; OG-MIX2026 Q&A", "R03" },
                    { "GEOSITER_VWRTU_R03", "APPROVED", "SOURCE_CLOCK", "TCP_PUSH", "Geositer", null, "VW-RTU", "SL651 ASCII 30/32/33/37H; TT yyMMddHHmm theo đồng hồ thiết bị – múi giờ phải xác minh tại thiết bị (GEO-R03-SRS-10).", "AitoMonitoring_GEOSITER_R03_SRS_ICD; Vibrating Wire RTU Parsing (EN)", "R03" },
                    { "HUASI_C2000_R02", "BLOCKED_VENDOR_SPEC", "SOURCE_CLOCK", "SFTP_FILE", "Huasi", null, "C2000", "Chưa có CSV thật của hãng (C2K-M01) và hệ trục X/Y/Z (C2K-M02): chỉ nhận và lưu tệp, không phân tích.", "AitoMonitoring_HUASI_C2000_SRS-ICD_ThuatToan_R02", "R02" },
                    { "HUASI_DCT20S_R02", "APPROVED", "SOURCE_CLOCK", "TCP_PUSH", "Huasi", 300, "DCT20S", "Chu kỳ dây rung >= 300 s theo thư hãng (DCT-M01). Lệnh lịch sử D0/D2/D3 khóa đến khi có bản tin hãng (DCT-M02).", "AitoMonitoring_HUASI_DCT20S_SRS-ICD_ThuatToan_R02; Huasi DCT20S V2.3.2", "R02" },
                    { "SENECA_Z8AI_R02", "APPROVED", "EDGE_ASSIGNED", "MODBUS_RTU", "Seneca", null, "Z-8AI", "Không có đồng hồ mẫu: thời gian = lúc collector đọc (EDGE_ASSIGNED). Chỉ đọc; ghi cấu hình là bảo trì có phê duyệt.", "AitoMonitoring_SENECA_Z8AI_SRS-ICD_ThuatToan_R02_TCP_4G; BIEN_BAN_CHOT_SENECA_R02; Seneca MI00259-3-EN", "R02" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_datalogger_profile_code",
                schema: "core",
                table: "datalogger",
                column: "profile_code");

            migrationBuilder.AddCheckConstraint(
                name: "ck_datalogger_transport",
                schema: "core",
                table: "datalogger",
                sql: "transport IS NULL OR transport IN ('RS485','MODBUS_TCP','TCP_PUSH','SFTP_FILE','HTTP_PUSH','MQTT')");

            migrationBuilder.CreateIndex(
                name: "ix_edge_diagnostic_source_identity_id_occurred_at",
                schema: "ops",
                table: "edge_diagnostic",
                columns: new[] { "source_identity_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_raw_artifact_project_id_received_at",
                schema: "ingest",
                table: "raw_artifact",
                columns: new[] { "project_id", "received_at" });

            migrationBuilder.CreateIndex(
                name: "ix_raw_artifact_source_identity_id_sha256",
                schema: "ingest",
                table: "raw_artifact",
                columns: new[] { "source_identity_id", "sha256" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_unregistered_device_source_identity_id_manufacturer_serial_",
                schema: "ingest",
                table: "unregistered_device",
                columns: new[] { "source_identity_id", "manufacturer", "serial_number" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_datalogger_device_profiles_profile_code",
                schema: "core",
                table: "datalogger",
                column: "profile_code",
                principalSchema: "core",
                principalTable: "device_profile",
                principalColumn: "code",
                onDelete: ReferentialAction.Restrict);

            // Bản tin gốc thiết bị là bằng chứng: không sửa nội dung/hash, không xóa (dùng lại hàm của G1_001).
            migrationBuilder.Sql(@"
CREATE TRIGGER tg_raw_artifact_bat_bien BEFORE UPDATE OF content, sha256, size_bytes, captured_at OR DELETE ON ingest.raw_artifact
  FOR EACH ROW EXECUTE FUNCTION ingest.chan_sua_bang_chung();");

            // Vai trò ứng dụng (chỉ tồn tại trên VPS): quyền tối thiểu cho bảng mới – không DELETE.
            migrationBuilder.Sql(@"
DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
    GRANT SELECT ON core.device_profile TO aito_app;
    GRANT SELECT, INSERT, UPDATE ON ingest.raw_artifact, ingest.unregistered_device, ops.collector_health TO aito_app;
    GRANT SELECT, INSERT ON ops.edge_diagnostic TO aito_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS tg_raw_artifact_bat_bien ON ingest.raw_artifact;");
            migrationBuilder.DropForeignKey(
                name: "fk_datalogger_device_profiles_profile_code",
                schema: "core",
                table: "datalogger");

            migrationBuilder.DropTable(
                name: "collector_health",
                schema: "ops");

            migrationBuilder.DropTable(
                name: "device_profile",
                schema: "core");

            migrationBuilder.DropTable(
                name: "edge_diagnostic",
                schema: "ops");

            migrationBuilder.DropTable(
                name: "raw_artifact",
                schema: "ingest");

            migrationBuilder.DropTable(
                name: "unregistered_device",
                schema: "ingest");

            migrationBuilder.DropIndex(
                name: "ix_datalogger_profile_code",
                schema: "core",
                table: "datalogger");

            migrationBuilder.DropCheckConstraint(
                name: "ck_datalogger_transport",
                schema: "core",
                table: "datalogger");

            migrationBuilder.DropColumn(
                name: "clock_timezone",
                schema: "core",
                table: "datalogger");

            migrationBuilder.DropColumn(
                name: "connection_config",
                schema: "core",
                table: "datalogger");

            migrationBuilder.DropColumn(
                name: "profile_code",
                schema: "core",
                table: "datalogger");

            migrationBuilder.DropColumn(
                name: "transport",
                schema: "core",
                table: "datalogger");
        }
    }
}
