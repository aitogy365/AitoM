using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TOOLS_001_CongCuCongKhai : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tool_lead",
                schema: "ops",
                columns: table => new
                {
                    lead_id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: true),
                    organization = table.Column<string>(type: "text", nullable: true),
                    phone = table.Column<string>(type: "text", nullable: true),
                    first_tool = table.Column<string>(type: "text", nullable: false),
                    key_hash = table.Column<string>(type: "text", nullable: false),
                    consent = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    uses = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tool_lead", x => x.lead_id);
                });

            migrationBuilder.CreateTable(
                name: "tool_usage",
                schema: "ops",
                columns: table => new
                {
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    tool = table.Column<string>(type: "text", nullable: false),
                    tier = table.Column<string>(type: "text", nullable: false),
                    count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tool_usage", x => new { x.day, x.tool, x.tier });
                });

            migrationBuilder.CreateIndex(
                name: "ix_tool_lead_email",
                schema: "ops",
                table: "tool_lead",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_tool_lead_key_hash",
                schema: "ops",
                table: "tool_lead",
                column: "key_hash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tool_lead",
                schema: "ops");

            migrationBuilder.DropTable(
                name: "tool_usage",
                schema: "ops");
        }
    }
}
