using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoGSM.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GD2_001_XuLyCanhBao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ack_due_at",
                schema: "alm",
                table: "episode",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "acked_at",
                schema: "alm",
                table: "episode",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "acked_by",
                schema: "alm",
                table: "episode",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "acked_rank",
                schema: "alm",
                table: "episode",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "close_cause",
                schema: "alm",
                table: "episode",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "close_override",
                schema: "alm",
                table: "episode",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "close_result",
                schema: "alm",
                table: "episode",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "closed_at",
                schema: "alm",
                table: "episode",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "closed_by",
                schema: "alm",
                table: "episode",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "level_since",
                schema: "alm",
                table: "episode",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "field_check",
                schema: "alm",
                columns: table => new
                {
                    check_id = table.Column<Guid>(type: "uuid", nullable: false),
                    episode_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    checked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    handheld_value = table.Column<double>(type: "double precision", nullable: true),
                    unit = table.Column<string>(type: "text", nullable: true),
                    note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_field_check", x => x.check_id);
                    table.ForeignKey(
                        name: "fk_field_check_episode_episode_id",
                        column: x => x.episode_id,
                        principalSchema: "alm",
                        principalTable: "episode",
                        principalColumn: "episode_id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Dữ liệu cũ: mốc lên cấp = lúc mở; hồ sơ đã hồi phục trước GD-2 coi như đã đóng (không dồn vào «cần xử lý»);
            // hồ sơ đang mở: hạn tiếp nhận theo «hạn tiếp nhận» (ackMinutes, JSON camelCase) của cấp hiện tại trong quy tắc.
            migrationBuilder.Sql("""
                UPDATE alm.episode SET level_since = opened_at WHERE level_since IS NULL;
                UPDATE alm.episode SET closed_at = cleared_at, close_result = 'Tự hồi phục – trước khi có chức năng Đóng (GD-2)', close_cause = 'Không ghi'
                  WHERE status = 'CLEARED' AND closed_at IS NULL;
                UPDATE alm.episode e SET ack_due_at = e.level_since + make_interval(mins => (lv->>'ackMinutes')::int)
                  FROM alm.threshold_rule r, jsonb_array_elements(r.levels) lv
                  WHERE r.rule_id = e.rule_id AND e.status = 'ACTIVE' AND (lv->>'rank')::int = e.level_rank AND (lv->>'ackMinutes') IS NOT NULL;
                """);

            migrationBuilder.CreateIndex(
                name: "ix_field_check_episode_id",
                schema: "alm",
                table: "field_check",
                column: "episode_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "field_check",
                schema: "alm");

            migrationBuilder.DropColumn(
                name: "ack_due_at",
                schema: "alm",
                table: "episode");

            migrationBuilder.DropColumn(
                name: "acked_at",
                schema: "alm",
                table: "episode");

            migrationBuilder.DropColumn(
                name: "acked_by",
                schema: "alm",
                table: "episode");

            migrationBuilder.DropColumn(
                name: "acked_rank",
                schema: "alm",
                table: "episode");

            migrationBuilder.DropColumn(
                name: "close_cause",
                schema: "alm",
                table: "episode");

            migrationBuilder.DropColumn(
                name: "close_override",
                schema: "alm",
                table: "episode");

            migrationBuilder.DropColumn(
                name: "close_result",
                schema: "alm",
                table: "episode");

            migrationBuilder.DropColumn(
                name: "closed_at",
                schema: "alm",
                table: "episode");

            migrationBuilder.DropColumn(
                name: "closed_by",
                schema: "alm",
                table: "episode");

            migrationBuilder.DropColumn(
                name: "level_since",
                schema: "alm",
                table: "episode");
        }
    }
}
