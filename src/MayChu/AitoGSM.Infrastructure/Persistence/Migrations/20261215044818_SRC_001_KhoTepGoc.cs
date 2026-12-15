using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoGSM.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SRC_001_KhoTepGoc : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "source_file",
                schema: "ingest",
                columns: table => new
                {
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    file_name = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    mime = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_source_file", x => new { x.project_id, x.sha256, x.kind });
                    table.CheckConstraint("ck_source_file_kind", "kind IN ('CSV','DRAWING','IMAGE')");
                    table.ForeignKey(
                        name: "fk_source_file_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
                    GRANT SELECT, INSERT ON ingest.source_file TO aito_app;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "source_file",
                schema: "ingest");
        }
    }
}
