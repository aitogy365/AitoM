using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoGSM.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LV_001_GiaTriHienThoi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "latest_value",
                schema: "core",
                columns: table => new
                {
                    measurement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    value = table.Column<double>(type: "double precision", nullable: true),
                    text = table.Column<string>(type: "text", nullable: true),
                    unit = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    quality = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    measured_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_latest_value", x => x.measurement_id);
                    table.CheckConstraint("ck_latest_value_source", "source IN ('RAW','ENG')");
                    table.ForeignKey(
                        name: "fk_latest_value_measurements_measurement_id",
                        column: x => x.measurement_id,
                        principalSchema: "core",
                        principalTable: "measurement",
                        principalColumn: "measurement_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_latest_value_project_id",
                schema: "core",
                table: "latest_value",
                column: "project_id");

            // tài khoản ứng dụng (OI-28): đọc + ghi UPSERT giá trị hiện thời
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
                    GRANT SELECT, INSERT, UPDATE ON core.latest_value TO aito_app;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "latest_value",
                schema: "core");
        }
    }
}
