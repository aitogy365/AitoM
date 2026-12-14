using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EDGE_002_MotMayNhieuDuAn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "edge_machine_identity",
                schema: "ops",
                columns: table => new
                {
                    machine_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_identity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    linked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_edge_machine_identity", x => new { x.machine_id, x.source_identity_id });
                    table.ForeignKey(
                        name: "fk_edge_machine_identity_edge_machine_machine_id",
                        column: x => x.machine_id,
                        principalSchema: "ops",
                        principalTable: "edge_machine",
                        principalColumn: "machine_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_edge_machine_identity_source_identity_source_identity_id",
                        column: x => x.source_identity_id,
                        principalSchema: "core",
                        principalTable: "source_identity",
                        principalColumn: "source_identity_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_edge_machine_identity_source_identity_id",
                schema: "ops",
                table: "edge_machine_identity",
                column: "source_identity_id",
                unique: true);

            // Máy đang gán một dự án → liên kết đầu tiên (giữ nguyên hoạt động hiện có)
            migrationBuilder.Sql(@"
INSERT INTO ops.edge_machine_identity (machine_id, source_identity_id, linked_at)
SELECT m.machine_id, m.source_identity_id, m.first_seen_at FROM ops.edge_machine m
WHERE m.source_identity_id IS NOT NULL
ON CONFLICT DO NOTHING;
DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
    GRANT SELECT, INSERT, UPDATE, DELETE ON ops.edge_machine_identity TO aito_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "edge_machine_identity",
                schema: "ops");
        }
    }
}
