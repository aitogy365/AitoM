using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoGSM.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DRW_001_BanVeNen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "drawing",
                schema: "geo",
                columns: table => new
                {
                    drawing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    file_name = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    crs_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    unit_to_metre = table.Column<double>(type: "double precision", nullable: false),
                    min_x = table.Column<double>(type: "double precision", nullable: false),
                    min_y = table.Column<double>(type: "double precision", nullable: false),
                    max_x = table.Column<double>(type: "double precision", nullable: false),
                    max_y = table.Column<double>(type: "double precision", nullable: false),
                    item_count = table.Column<int>(type: "integer", nullable: false),
                    source_type = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    image_mime = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    georef = table.Column<string>(type: "jsonb", nullable: true),
                    markup = table.Column<string>(type: "jsonb", nullable: true),
                    vector = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_drawing", x => x.drawing_id);
                    table.CheckConstraint("ck_drawing_kind", "kind IN ('PLAN','SECTION')");
                    table.CheckConstraint("ck_drawing_source", "source_type IN ('CAD','IMAGE')");
                    table.ForeignKey(
                        name: "fk_drawing_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "drawing_placement",
                schema: "geo",
                columns: table => new
                {
                    drawing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    point_id = table.Column<Guid>(type: "uuid", nullable: false),
                    x = table.Column<double>(type: "double precision", nullable: false),
                    y = table.Column<double>(type: "double precision", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_drawing_placement", x => new { x.drawing_id, x.point_id });
                    table.ForeignKey(
                        name: "fk_drawing_placement_drawing_drawing_id",
                        column: x => x.drawing_id,
                        principalSchema: "geo",
                        principalTable: "drawing",
                        principalColumn: "drawing_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_drawing_placement_monitoring_point_point_id",
                        column: x => x.point_id,
                        principalSchema: "core",
                        principalTable: "monitoring_point",
                        principalColumn: "point_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_drawing_project_id",
                schema: "geo",
                table: "drawing",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_drawing_placement_point_id",
                schema: "geo",
                table: "drawing_placement",
                column: "point_id");

            // tài khoản ứng dụng (OI-28): bản vẽ (thêm / sửa / xóa mềm) + vị trí đặt cảm biến (thêm / sửa / xóa)
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
                    GRANT SELECT, INSERT, UPDATE ON geo.drawing TO aito_app;
                    GRANT SELECT, INSERT, UPDATE, DELETE ON geo.drawing_placement TO aito_app;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "drawing_placement",
                schema: "geo");

            migrationBuilder.DropTable(
                name: "drawing",
                schema: "geo");
        }
    }
}
