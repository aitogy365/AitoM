using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoGSM.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class N2_001_TrangThaiMqtt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "mqtt_connected_at",
                schema: "core",
                table: "gateway",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "mqtt_disconnected_at",
                schema: "core",
                table: "gateway",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "mqtt_connected_at",
                schema: "core",
                table: "gateway");

            migrationBuilder.DropColumn(
                name: "mqtt_disconnected_at",
                schema: "core",
                table: "gateway");
        }
    }
}
