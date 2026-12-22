using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoGSM.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RS26_001_GuiLeoThangCanhBao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_notification_transition_id_channel",
                schema: "alm",
                table: "notification");

            migrationBuilder.AddColumn<int>(
                name: "attempts",
                schema: "alm",
                table: "notification",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "error",
                schema: "alm",
                table: "notification",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_attempt_at",
                schema: "alm",
                table: "notification",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "reminder",
                schema: "alm",
                table: "notification",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "target",
                schema: "alm",
                table: "notification",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "tier",
                schema: "alm",
                table: "notification",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "ix_notification_transition_id_channel_tier_reminder_target",
                schema: "alm",
                table: "notification",
                columns: new[] { "transition_id", "channel", "tier", "reminder", "target" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_notification_transition_id_channel_tier_reminder_target",
                schema: "alm",
                table: "notification");

            migrationBuilder.DropColumn(
                name: "attempts",
                schema: "alm",
                table: "notification");

            migrationBuilder.DropColumn(
                name: "error",
                schema: "alm",
                table: "notification");

            migrationBuilder.DropColumn(
                name: "last_attempt_at",
                schema: "alm",
                table: "notification");

            migrationBuilder.DropColumn(
                name: "reminder",
                schema: "alm",
                table: "notification");

            migrationBuilder.DropColumn(
                name: "target",
                schema: "alm",
                table: "notification");

            migrationBuilder.DropColumn(
                name: "tier",
                schema: "alm",
                table: "notification");

            migrationBuilder.CreateIndex(
                name: "ix_notification_transition_id_channel",
                schema: "alm",
                table: "notification",
                columns: new[] { "transition_id", "channel" },
                unique: true);
        }
    }
}
