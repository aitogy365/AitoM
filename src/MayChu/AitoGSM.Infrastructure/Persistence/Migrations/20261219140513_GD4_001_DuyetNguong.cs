using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoGSM.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GD4_001_DuyetNguong : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_rule_status",
                schema: "alm",
                table: "threshold_rule");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rule_status",
                schema: "alm",
                table: "threshold_rule",
                sql: "status IN ('ACTIVE','REVOKED','SUPERSEDED','DRAFT','PENDING')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_rule_status",
                schema: "alm",
                table: "threshold_rule");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rule_status",
                schema: "alm",
                table: "threshold_rule",
                sql: "status IN ('ACTIVE','REVOKED','SUPERSEDED')");
        }
    }
}
