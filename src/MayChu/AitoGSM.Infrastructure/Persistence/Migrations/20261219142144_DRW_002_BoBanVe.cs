using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoGSM.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DRW_002_BoBanVe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "block",
                schema: "geo",
                table: "drawing",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "chainage_m",
                schema: "geo",
                table: "drawing",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "code",
                schema: "geo",
                table: "drawing",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "group",
                schema: "geo",
                table: "drawing",
                type: "character varying(4)",
                maxLength: 4,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "line_id",
                schema: "geo",
                table: "drawing",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "scale_h",
                schema: "geo",
                table: "drawing",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "scale_v",
                schema: "geo",
                table: "drawing",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "sort_order",
                schema: "geo",
                table: "drawing",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "view_dir",
                schema: "geo",
                table: "drawing",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "x_origin_m",
                schema: "geo",
                table: "drawing",
                type: "double precision",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "monitoring_line",
                schema: "geo",
                columns: table => new
                {
                    line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    geometry = table.Column<string>(type: "jsonb", nullable: false),
                    chainage_origin = table.Column<double>(type: "double precision", nullable: false),
                    section_half_width = table.Column<double>(type: "double precision", nullable: false),
                    plan_drawing_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_monitoring_line", x => x.line_id);
                    table.ForeignKey(
                        name: "fk_monitoring_line_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_drawing_group",
                schema: "geo",
                table: "drawing",
                sql: "\"group\" IS NULL OR \"group\" IN ('TMB','MCD','MCN')");

            migrationBuilder.CreateIndex(
                name: "ix_monitoring_line_project_id_code",
                schema: "geo",
                table: "monitoring_line",
                columns: new[] { "project_id", "code" },
                unique: true,
                filter: "deleted_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "monitoring_line",
                schema: "geo");

            migrationBuilder.DropCheckConstraint(
                name: "ck_drawing_group",
                schema: "geo",
                table: "drawing");

            migrationBuilder.DropColumn(
                name: "block",
                schema: "geo",
                table: "drawing");

            migrationBuilder.DropColumn(
                name: "chainage_m",
                schema: "geo",
                table: "drawing");

            migrationBuilder.DropColumn(
                name: "code",
                schema: "geo",
                table: "drawing");

            migrationBuilder.DropColumn(
                name: "group",
                schema: "geo",
                table: "drawing");

            migrationBuilder.DropColumn(
                name: "line_id",
                schema: "geo",
                table: "drawing");

            migrationBuilder.DropColumn(
                name: "scale_h",
                schema: "geo",
                table: "drawing");

            migrationBuilder.DropColumn(
                name: "scale_v",
                schema: "geo",
                table: "drawing");

            migrationBuilder.DropColumn(
                name: "sort_order",
                schema: "geo",
                table: "drawing");

            migrationBuilder.DropColumn(
                name: "view_dir",
                schema: "geo",
                table: "drawing");

            migrationBuilder.DropColumn(
                name: "x_origin_m",
                schema: "geo",
                table: "drawing");
        }
    }
}
