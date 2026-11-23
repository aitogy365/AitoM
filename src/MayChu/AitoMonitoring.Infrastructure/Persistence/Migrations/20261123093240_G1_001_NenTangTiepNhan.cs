using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class G1_001_NenTangTiepNhan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "ingest");

            migrationBuilder.EnsureSchema(
                name: "core");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:btree_gist", ",,")
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "customer",
                schema: "core",
                columns: table => new
                {
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer", x => x.customer_id);
                });

            migrationBuilder.CreateTable(
                name: "quantity_definition",
                schema: "core",
                columns: table => new
                {
                    quantity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    dimension = table.Column<string>(type: "text", nullable: false),
                    canonical_unit = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quantity_definition", x => x.quantity_id);
                });

            migrationBuilder.CreateTable(
                name: "project",
                schema: "core",
                columns: table => new
                {
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    timezone = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project", x => x.project_id);
                    table.ForeignKey(
                        name: "fk_project_customer_customer_id",
                        column: x => x.customer_id,
                        principalSchema: "core",
                        principalTable: "customer",
                        principalColumn: "customer_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "measurement",
                schema: "core",
                columns: table => new
                {
                    measurement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    point_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_measurement", x => x.measurement_id);
                    table.ForeignKey(
                        name: "fk_measurement_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_measurement_quantity_definition_quantity_id",
                        column: x => x.quantity_id,
                        principalSchema: "core",
                        principalTable: "quantity_definition",
                        principalColumn: "quantity_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "source_identity",
                schema: "core",
                columns: table => new
                {
                    source_identity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    display_name = table.Column<string>(type: "text", nullable: false),
                    secret_hash = table.Column<string>(type: "text", nullable: false),
                    credential_version = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_source_identity", x => x.source_identity_id);
                    table.ForeignKey(
                        name: "fk_source_identity_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "batch_journal",
                schema: "ingest",
                columns: table => new
                {
                    batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_identity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    schema_version = table.Column<string>(type: "text", nullable: false),
                    payload_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    payload = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sample_count = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receipt = table.Column<JsonDocument>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_batch_journal", x => x.batch_id);
                    table.ForeignKey(
                        name: "fk_batch_journal_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_batch_journal_source_identity_source_identity_id",
                        column: x => x.source_identity_id,
                        principalSchema: "core",
                        principalTable: "source_identity",
                        principalColumn: "source_identity_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "signal_source",
                schema: "core",
                columns: table => new
                {
                    signal_source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_identity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_signal_source", x => x.signal_source_id);
                    table.CheckConstraint("ck_signal_source_kind", "kind IN ('VIA_CHANNEL','DIRECT')");
                    table.ForeignKey(
                        name: "fk_signal_source_project_project_id",
                        column: x => x.project_id,
                        principalSchema: "core",
                        principalTable: "project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_signal_source_source_identity_source_identity_id",
                        column: x => x.source_identity_id,
                        principalSchema: "core",
                        principalTable: "source_identity",
                        principalColumn: "source_identity_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "outbox",
                schema: "ingest",
                columns: table => new
                {
                    job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    leased_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox", x => x.job_id);
                    table.ForeignKey(
                        name: "fk_outbox_batch_journal_batch_id",
                        column: x => x.batch_id,
                        principalSchema: "ingest",
                        principalTable: "batch_journal",
                        principalColumn: "batch_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sample_conflict",
                schema: "ingest",
                columns: table => new
                {
                    conflict_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_identity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_sample_id = table.Column<string>(type: "text", nullable: false),
                    signal_source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    measurement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    existing_payload_hash = table.Column<string>(type: "text", nullable: false),
                    new_payload_hash = table.Column<string>(type: "text", nullable: false),
                    detected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    resolution = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sample_conflict", x => x.conflict_id);
                    table.ForeignKey(
                        name: "fk_sample_conflict_batch_journal_batch_id",
                        column: x => x.batch_id,
                        principalSchema: "ingest",
                        principalTable: "batch_journal",
                        principalColumn: "batch_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sample_ledger",
                schema: "ingest",
                columns: table => new
                {
                    sample_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_identity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_sample_id = table.Column<string>(type: "text", nullable: false),
                    signal_source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    measurement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    measured_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    server_received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    payload_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    reason_code = table.Column<string>(type: "text", nullable: true),
                    mapping_revision = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sample_ledger", x => x.sample_id);
                    table.CheckConstraint("ck_sample_status", "status IN ('ACCEPTED','QUARANTINED')");
                    table.ForeignKey(
                        name: "fk_sample_ledger_batch_journal_batch_id",
                        column: x => x.batch_id,
                        principalSchema: "ingest",
                        principalTable: "batch_journal",
                        principalColumn: "batch_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "source_mapping_version",
                schema: "core",
                columns: table => new
                {
                    mapping_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    signal_source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    measurement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sensor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    channel_id = table.Column<Guid>(type: "uuid", nullable: true),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    change_reason = table.Column<string>(type: "text", nullable: false),
                    changed_by = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_source_mapping_version", x => x.mapping_version_id);
                    table.CheckConstraint("ck_source_mapping_interval", "effective_to IS NULL OR effective_to > effective_from");
                    table.ForeignKey(
                        name: "fk_source_mapping_version_measurement_measurement_id",
                        column: x => x.measurement_id,
                        principalSchema: "core",
                        principalTable: "measurement",
                        principalColumn: "measurement_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_source_mapping_version_signal_source_signal_source_id",
                        column: x => x.signal_source_id,
                        principalSchema: "core",
                        principalTable: "signal_source",
                        principalColumn: "signal_source_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_batch_journal_project_id",
                schema: "ingest",
                table: "batch_journal",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_batch_journal_source_identity_id_accepted_at",
                schema: "ingest",
                table: "batch_journal",
                columns: new[] { "source_identity_id", "accepted_at" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_code",
                schema: "core",
                table: "customer",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_measurement_project_id_code",
                schema: "core",
                table: "measurement",
                columns: new[] { "project_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_measurement_quantity_id",
                schema: "core",
                table: "measurement",
                column: "quantity_id");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_batch_id",
                schema: "ingest",
                table: "outbox",
                column: "batch_id");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_status_next_attempt_at",
                schema: "ingest",
                table: "outbox",
                columns: new[] { "status", "next_attempt_at" });

            migrationBuilder.CreateIndex(
                name: "ix_project_customer_id_code",
                schema: "core",
                table: "project",
                columns: new[] { "customer_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_quantity_definition_code",
                schema: "core",
                table: "quantity_definition",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sample_conflict_batch_id",
                schema: "ingest",
                table: "sample_conflict",
                column: "batch_id");

            migrationBuilder.CreateIndex(
                name: "ix_sample_ledger_batch_id",
                schema: "ingest",
                table: "sample_ledger",
                column: "batch_id");

            migrationBuilder.CreateIndex(
                name: "ix_sample_ledger_project_id_measured_at",
                schema: "ingest",
                table: "sample_ledger",
                columns: new[] { "project_id", "measured_at" });

            migrationBuilder.CreateIndex(
                name: "ux_sample_identity",
                schema: "ingest",
                table: "sample_ledger",
                columns: new[] { "source_identity_id", "source_sample_id", "signal_source_id", "measurement_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_signal_source_project_id",
                schema: "core",
                table: "signal_source",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_signal_source_source_identity_id",
                schema: "core",
                table: "signal_source",
                column: "source_identity_id");

            migrationBuilder.CreateIndex(
                name: "ix_source_identity_project_id",
                schema: "core",
                table: "source_identity",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_source_identity_secret_hash",
                schema: "core",
                table: "source_identity",
                column: "secret_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_source_mapping_version_measurement_id",
                schema: "core",
                table: "source_mapping_version",
                column: "measurement_id");

            migrationBuilder.CreateIndex(
                name: "ix_source_mapping_version_signal_source_id_effective_from",
                schema: "core",
                table: "source_mapping_version",
                columns: new[] { "signal_source_id", "effective_from" });

            // R-01 / QA-06 / ICD-01 §4: không cho hai ánh xạ ĐANG GHI NHẬN của cùng nguồn chồng lấn thời gian hiệu lực.
            // Khoảng nửa mở [effective_from, effective_to). Bản bị thay thế (superseded_at NOT NULL) không tham gia.
            migrationBuilder.Sql(@"
ALTER TABLE core.source_mapping_version
  ADD CONSTRAINT ex_source_mapping_no_overlap
  EXCLUDE USING gist (
    signal_source_id WITH =,
    tstzrange(effective_from, effective_to, '[)') WITH &&
  ) WHERE (superseded_at IS NULL);");

            // Sổ chống trùng và nhật ký lô là bằng chứng: chặn UPDATE nội dung/DELETE ở mức CSDL (raw bất biến – NFR-DATA-01).
            migrationBuilder.Sql(@"
CREATE OR REPLACE FUNCTION ingest.chan_sua_bang_chung() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'Bang chung tiep nhan la bat bien (%.%)', TG_TABLE_SCHEMA, TG_TABLE_NAME
    USING ERRCODE = 'integrity_constraint_violation';
END $$;
CREATE TRIGGER tg_batch_journal_bat_bien BEFORE UPDATE OF payload, payload_hash OR DELETE ON ingest.batch_journal
  FOR EACH ROW EXECUTE FUNCTION ingest.chan_sua_bang_chung();
CREATE TRIGGER tg_sample_ledger_bat_bien BEFORE UPDATE OF payload_hash, measured_at, source_sample_id OR DELETE ON ingest.sample_ledger
  FOR EACH ROW EXECUTE FUNCTION ingest.chan_sua_bang_chung();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS tg_batch_journal_bat_bien ON ingest.batch_journal; DROP TRIGGER IF EXISTS tg_sample_ledger_bat_bien ON ingest.sample_ledger; DROP FUNCTION IF EXISTS ingest.chan_sua_bang_chung();");
            migrationBuilder.Sql("ALTER TABLE core.source_mapping_version DROP CONSTRAINT IF EXISTS ex_source_mapping_no_overlap;");
            migrationBuilder.DropTable(
                name: "outbox",
                schema: "ingest");

            migrationBuilder.DropTable(
                name: "sample_conflict",
                schema: "ingest");

            migrationBuilder.DropTable(
                name: "sample_ledger",
                schema: "ingest");

            migrationBuilder.DropTable(
                name: "source_mapping_version",
                schema: "core");

            migrationBuilder.DropTable(
                name: "batch_journal",
                schema: "ingest");

            migrationBuilder.DropTable(
                name: "measurement",
                schema: "core");

            migrationBuilder.DropTable(
                name: "signal_source",
                schema: "core");

            migrationBuilder.DropTable(
                name: "quantity_definition",
                schema: "core");

            migrationBuilder.DropTable(
                name: "source_identity",
                schema: "core");

            migrationBuilder.DropTable(
                name: "project",
                schema: "core");

            migrationBuilder.DropTable(
                name: "customer",
                schema: "core");
        }
    }
}
