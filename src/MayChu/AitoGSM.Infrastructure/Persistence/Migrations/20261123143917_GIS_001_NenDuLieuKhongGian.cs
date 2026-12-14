using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GIS_001_NenDuLieuKhongGian : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "geo");

            migrationBuilder.CreateTable(
                name: "depth_position",
                schema: "geo",
                columns: table => new
                {
                    depth_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    point_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sensor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    element_id = table.Column<Guid>(type: "uuid", nullable: true),
                    measured_depth_m = table.Column<double>(type: "double precision", nullable: false),
                    tip_elevation_m = table.Column<double>(type: "double precision", nullable: true),
                    vertical_datum = table.Column<string>(type: "text", nullable: true),
                    inclined = table.Column<bool>(type: "boolean", nullable: false),
                    source_doc = table.Column<string>(type: "text", nullable: false),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    approved_by = table.Column<string>(type: "text", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    note = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_depth_position", x => x.depth_id);
                    table.CheckConstraint("ck_depth_interval", "effective_to IS NULL OR effective_to > effective_from");
                    table.CheckConstraint("ck_depth_md", "measured_depth_m >= 0");
                    table.CheckConstraint("ck_depth_status", "status IN ('DRAFT','APPROVED','REJECTED')");
                    table.ForeignKey(
                        name: "fk_depth_position_monitoring_point_point_id",
                        column: x => x.point_id,
                        principalSchema: "core",
                        principalTable: "monitoring_point",
                        principalColumn: "point_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_depth_position_physical_sensor_sensor_id",
                        column: x => x.sensor_id,
                        principalSchema: "core",
                        principalTable: "physical_sensor",
                        principalColumn: "sensor_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "geometry_version",
                schema: "geo",
                columns: table => new
                {
                    geometry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    object_kind = table.Column<string>(type: "text", nullable: false),
                    object_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    source_crs = table.Column<string>(type: "text", nullable: false),
                    source_east = table.Column<double>(type: "double precision", nullable: false),
                    source_north = table.Column<double>(type: "double precision", nullable: false),
                    elevation = table.Column<double>(type: "double precision", nullable: true),
                    elevation_type = table.Column<string>(type: "text", nullable: true),
                    vertical_datum = table.Column<string>(type: "text", nullable: true),
                    accuracy_m = table.Column<double>(type: "double precision", nullable: true),
                    method = table.Column<string>(type: "text", nullable: false),
                    source_doc = table.Column<string>(type: "text", nullable: false),
                    source_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    horizontal_datum = table.Column<string>(type: "text", nullable: true),
                    wgs84_lon = table.Column<double>(type: "double precision", nullable: true),
                    wgs84_lat = table.Column<double>(type: "double precision", nullable: true),
                    transform_note = table.Column<string>(type: "text", nullable: true),
                    transform_revision = table.Column<string>(type: "text", nullable: true),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    approved_by = table.Column<string>(type: "text", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    note = table.Column<string>(type: "text", nullable: true),
                    import_batch_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_geometry_version", x => x.geometry_id);
                    table.CheckConstraint("ck_geometry_elevation_type", "elevation_type IS NULL OR elevation_type IN ('ENGINEERING','ELLIPSOIDAL')");
                    table.CheckConstraint("ck_geometry_interval", "effective_to IS NULL OR effective_to > effective_from");
                    table.CheckConstraint("ck_geometry_kind", "kind IN ('DESIGN','AS_BUILT')");
                    table.CheckConstraint("ck_geometry_object_kind", "object_kind IN ('PROJECT','STATION','POINT')");
                    table.CheckConstraint("ck_geometry_status", "status IN ('DRAFT','APPROVED','REJECTED')");
                    table.CheckConstraint("ck_geometry_wgs84", "(wgs84_lon IS NULL) = (wgs84_lat IS NULL) AND (wgs84_lon IS NULL OR (wgs84_lon BETWEEN -180 AND 180 AND wgs84_lat BETWEEN -90 AND 90))");
                    table.ForeignKey(
                        name: "fk_geometry_version_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "import_batch",
                schema: "geo",
                columns: table => new
                {
                    batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    format = table.Column<string>(type: "text", nullable: false),
                    file_name = table.Column<string>(type: "text", nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    sha256 = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    preview = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    row_count = table.Column<int>(type: "integer", nullable: false),
                    error_count = table.Column<int>(type: "integer", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    confirmed_by = table.Column<string>(type: "text", nullable: true),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_batch", x => x.batch_id);
                    table.CheckConstraint("ck_import_format", "format IN ('CSV','GEOJSON')");
                    table.CheckConstraint("ck_import_status", "status IN ('PREVIEW','CONFIRMED','DISCARDED')");
                    table.ForeignKey(
                        name: "fk_import_batch_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "local_crs",
                schema: "geo",
                columns: table => new
                {
                    code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    proj_definition = table.Column<string>(type: "text", nullable: false),
                    source_doc = table.Column<string>(type: "text", nullable: false),
                    verification_note = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    approved_by = table.Column<string>(type: "text", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_local_crs", x => x.code);
                    table.CheckConstraint("ck_local_crs_status", "status IN ('DRAFT','APPROVED','REJECTED')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_depth_position_point_id_measured_depth_m",
                schema: "geo",
                table: "depth_position",
                columns: new[] { "point_id", "measured_depth_m" });

            migrationBuilder.CreateIndex(
                name: "ix_depth_position_sensor_id",
                schema: "geo",
                table: "depth_position",
                column: "sensor_id");

            migrationBuilder.CreateIndex(
                name: "ix_geometry_version_project_id_object_kind_object_id",
                schema: "geo",
                table: "geometry_version",
                columns: new[] { "project_id", "object_kind", "object_id" });

            migrationBuilder.CreateIndex(
                name: "ix_geometry_version_project_id_wgs84_lon_wgs84_lat",
                schema: "geo",
                table: "geometry_version",
                columns: new[] { "project_id", "wgs84_lon", "wgs84_lat" });

            migrationBuilder.CreateIndex(
                name: "ix_import_batch_project_id_created_at",
                schema: "geo",
                table: "import_batch",
                columns: new[] { "project_id", "created_at" });

            // GIS-D02: mỗi đối tượng chỉ MỘT vị trí ĐÃ DUYỆT còn hiệu lực tại một thời điểm; mỗi cảm biến một vị trí chiều sâu.
            migrationBuilder.Sql(@"
ALTER TABLE geo.geometry_version ADD CONSTRAINT ex_geometry_approved_no_overlap EXCLUDE USING gist (
  object_kind WITH =, object_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&) WHERE (status = 'APPROVED' AND superseded_at IS NULL);
ALTER TABLE geo.depth_position ADD CONSTRAINT ex_depth_approved_no_overlap EXCLUDE USING gist (
  sensor_id WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&) WHERE (status = 'APPROVED' AND superseded_at IS NULL);");

            // Hình học trình bày WGS84 suy ra từ kinh/vĩ đã chuyển (không nhập tay) + chỉ mục không gian cho bbox/lân cận.
            migrationBuilder.Sql(@"
ALTER TABLE geo.geometry_version ADD COLUMN geom geometry(Point, 4326)
  GENERATED ALWAYS AS (CASE WHEN wgs84_lon IS NULL THEN NULL ELSE ST_SetSRID(ST_MakePoint(wgs84_lon, wgs84_lat), 4326) END) STORED;
CREATE INDEX ix_geometry_version_geom ON geo.geometry_version USING gist (geom);");

            // Vai trò ứng dụng (chỉ có trên VPS): quyền tối thiểu – không DELETE.
            migrationBuilder.Sql(@"
DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
    GRANT USAGE ON SCHEMA geo TO aito_app;
    GRANT SELECT, INSERT, UPDATE ON geo.local_crs, geo.geometry_version, geo.depth_position, geo.import_batch TO aito_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "depth_position",
                schema: "geo");

            migrationBuilder.DropTable(
                name: "geometry_version",
                schema: "geo");

            migrationBuilder.DropTable(
                name: "import_batch",
                schema: "geo");

            migrationBuilder.DropTable(
                name: "local_crs",
                schema: "geo");
        }
    }
}
