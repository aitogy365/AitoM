using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class G4_001_XacThucHaiLop : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "mfa_enabled_at",
                schema: "auth",
                table: "account",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "mfa_last_step",
                schema: "auth",
                table: "account",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<byte[]>(
                name: "mfa_pending_secret_protected",
                schema: "auth",
                table: "account",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<string[]>(
                name: "mfa_recovery_hashes",
                schema: "auth",
                table: "account",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.AddColumn<byte[]>(
                name: "mfa_secret_protected",
                schema: "auth",
                table: "account",
                type: "bytea",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "mfa_enabled_at",
                schema: "auth",
                table: "account");

            migrationBuilder.DropColumn(
                name: "mfa_last_step",
                schema: "auth",
                table: "account");

            migrationBuilder.DropColumn(
                name: "mfa_pending_secret_protected",
                schema: "auth",
                table: "account");

            migrationBuilder.DropColumn(
                name: "mfa_recovery_hashes",
                schema: "auth",
                table: "account");

            migrationBuilder.DropColumn(
                name: "mfa_secret_protected",
                schema: "auth",
                table: "account");
        }
    }
}
