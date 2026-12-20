using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoGSM.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GD6_002_DuyetThuocTinhBanVe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "meta_decided_at",
                schema: "geo",
                table: "drawing",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "meta_decided_by",
                schema: "geo",
                table: "drawing",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "meta_reject_reason",
                schema: "geo",
                table: "drawing",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "meta_status",
                schema: "geo",
                table: "drawing",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "meta_submitted_at",
                schema: "geo",
                table: "drawing",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "meta_submitted_by",
                schema: "geo",
                table: "drawing",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pending_meta",
                schema: "geo",
                table: "drawing",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "meta_decided_at",
                schema: "geo",
                table: "drawing");

            migrationBuilder.DropColumn(
                name: "meta_decided_by",
                schema: "geo",
                table: "drawing");

            migrationBuilder.DropColumn(
                name: "meta_reject_reason",
                schema: "geo",
                table: "drawing");

            migrationBuilder.DropColumn(
                name: "meta_status",
                schema: "geo",
                table: "drawing");

            migrationBuilder.DropColumn(
                name: "meta_submitted_at",
                schema: "geo",
                table: "drawing");

            migrationBuilder.DropColumn(
                name: "meta_submitted_by",
                schema: "geo",
                table: "drawing");

            migrationBuilder.DropColumn(
                name: "pending_meta",
                schema: "geo",
                table: "drawing");
        }
    }
}
