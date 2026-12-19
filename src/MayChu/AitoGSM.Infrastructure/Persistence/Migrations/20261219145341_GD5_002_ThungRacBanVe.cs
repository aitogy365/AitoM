using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoGSM.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GD5_002_ThungRacBanVe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_trash_kind",
                schema: "ops",
                table: "trash_item");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trash_kind",
                schema: "ops",
                table: "trash_item",
                sql: "kind IN ('CUSTOMER','PROJECT','ACCOUNT','DATALOGGER','SENSOR','CHANNEL','GATEWAY','WORK_ORDER','MAINTENANCE_PLAN','ANALYSIS_RUN','DRAWING')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_trash_kind",
                schema: "ops",
                table: "trash_item");

            migrationBuilder.AddCheckConstraint(
                name: "ck_trash_kind",
                schema: "ops",
                table: "trash_item",
                sql: "kind IN ('CUSTOMER','PROJECT','ACCOUNT','DATALOGGER','SENSOR','CHANNEL','GATEWAY','WORK_ORDER','MAINTENANCE_PLAN','ANALYSIS_RUN')");
        }
    }
}
