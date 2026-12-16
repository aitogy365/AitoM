using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoGSM.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class C1_002_XoaVinhVienHaiNguoi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "purge_requested_at",
                schema: "ops",
                table: "trash_item",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "purge_requested_by",
                schema: "ops",
                table: "trash_item",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "purge_requested_at",
                schema: "ops",
                table: "trash_item");

            migrationBuilder.DropColumn(
                name: "purge_requested_by",
                schema: "ops",
                table: "trash_item");
        }
    }
}
