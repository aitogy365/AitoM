using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ALM_001_CanhBaoVuotNguong : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "alm");

            migrationBuilder.CreateTable(
                name: "episode",
                schema: "alm",
                columns: table => new
                {
                    episode_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    measurement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rule_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    level_rank = table.Column<int>(type: "integer", nullable: false),
                    level_code = table.Column<string>(type: "text", nullable: false),
                    level_label = table.Column<string>(type: "text", nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    opened_reading_key = table.Column<string>(type: "text", nullable: false),
                    detected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_value = table.Column<double>(type: "double precision", nullable: true),
                    last_limit = table.Column<double>(type: "double precision", nullable: true),
                    unit = table.Column<string>(type: "text", nullable: false),
                    last_measured_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    peak_value = table.Column<double>(type: "double precision", nullable: true),
                    cleared_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cleared_reading_key = table.Column<string>(type: "text", nullable: true),
                    transition_count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_episode", x => x.episode_id);
                    table.CheckConstraint("ck_episode_status", "status IN ('ACTIVE','CLEARED')");
                });

            migrationBuilder.CreateTable(
                name: "evaluation",
                schema: "alm",
                columns: table => new
                {
                    evaluation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    measurement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rule_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rule_revision = table.Column<int>(type: "integer", nullable: false),
                    reading_key = table.Column<string>(type: "text", nullable: false),
                    result_version = table.Column<int>(type: "integer", nullable: false),
                    source = table.Column<string>(type: "text", nullable: false),
                    measured_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    value = table.Column<double>(type: "double precision", nullable: true),
                    unit = table.Column<string>(type: "text", nullable: true),
                    quality = table.Column<string>(type: "text", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false),
                    level = table.Column<string>(type: "text", nullable: true),
                    compared = table.Column<double>(type: "double precision", nullable: true),
                    limit = table.Column<double>(type: "double precision", nullable: true),
                    reason = table.Column<string>(type: "text", nullable: false),
                    historical_only = table.Column<bool>(type: "boolean", nullable: false),
                    evaluated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_evaluation", x => x.evaluation_id);
                });

            migrationBuilder.CreateTable(
                name: "measurement_state",
                schema: "alm",
                columns: table => new
                {
                    measurement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tracker = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    open_episode_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_live_measured_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_live_state = table.Column<string>(type: "text", nullable: true),
                    last_value = table.Column<double>(type: "double precision", nullable: true),
                    last_calibration_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_zero_id = table.Column<Guid>(type: "uuid", nullable: true),
                    watermark = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_measurement_state", x => x.measurement_id);
                });

            migrationBuilder.CreateTable(
                name: "notification",
                schema: "alm",
                columns: table => new
                {
                    notification_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    episode_id = table.Column<Guid>(type: "uuid", nullable: false),
                    transition_id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel = table.Column<string>(type: "text", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notification", x => x.notification_id);
                });

            migrationBuilder.CreateTable(
                name: "read_receipt",
                schema: "alm",
                columns: table => new
                {
                    episode_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_read_receipt", x => new { x.episode_id, x.account_id });
                });

            migrationBuilder.CreateTable(
                name: "threshold_rule",
                schema: "alm",
                columns: table => new
                {
                    rule_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rule_key = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    measurement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit = table.Column<string>(type: "text", nullable: false),
                    phase = table.Column<string>(type: "text", nullable: true),
                    levels = table.Column<JsonDocument>(type: "jsonb", nullable: false),
                    source_document = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    approved_by = table.Column<string>(type: "text", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    note = table.Column<string>(type: "text", nullable: true),
                    revoked_reason = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_threshold_rule", x => x.rule_id);
                    table.CheckConstraint("ck_rule_interval", "effective_to IS NULL OR effective_to > effective_from");
                    table.CheckConstraint("ck_rule_status", "status IN ('ACTIVE','REVOKED','SUPERSEDED')");
                    table.ForeignKey(
                        name: "fk_threshold_rule_measurements_measurement_id",
                        column: x => x.measurement_id,
                        principalSchema: "core",
                        principalTable: "measurement",
                        principalColumn: "measurement_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "transition",
                schema: "alm",
                columns: table => new
                {
                    transition_id = table.Column<Guid>(type: "uuid", nullable: false),
                    episode_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seq = table.Column<int>(type: "integer", nullable: false),
                    from_rank = table.Column<int>(type: "integer", nullable: false),
                    to_rank = table.Column<int>(type: "integer", nullable: false),
                    from_level = table.Column<string>(type: "text", nullable: true),
                    to_level = table.Column<string>(type: "text", nullable: true),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    detected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cause_reading_key = table.Column<string>(type: "text", nullable: false),
                    rule_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rule_revision = table.Column<int>(type: "integer", nullable: false),
                    value = table.Column<double>(type: "double precision", nullable: true),
                    limit = table.Column<double>(type: "double precision", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transition", x => x.transition_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_episode_project_id_status_last_measured_at",
                schema: "alm",
                table: "episode",
                columns: new[] { "project_id", "status", "last_measured_at" });

            migrationBuilder.CreateIndex(
                name: "ux_episode_one_active",
                schema: "alm",
                table: "episode",
                column: "measurement_id",
                unique: true,
                filter: "status = 'ACTIVE'");

            migrationBuilder.CreateIndex(
                name: "ix_evaluation_measurement_id_measured_at",
                schema: "alm",
                table: "evaluation",
                columns: new[] { "measurement_id", "measured_at" });

            migrationBuilder.CreateIndex(
                name: "ix_evaluation_rule_id_reading_key_result_version",
                schema: "alm",
                table: "evaluation",
                columns: new[] { "rule_id", "reading_key", "result_version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_notification_transition_id_channel",
                schema: "alm",
                table: "notification",
                columns: new[] { "transition_id", "channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_threshold_rule_measurement_id",
                schema: "alm",
                table: "threshold_rule",
                column: "measurement_id");

            migrationBuilder.CreateIndex(
                name: "ix_threshold_rule_project_id_measurement_id",
                schema: "alm",
                table: "threshold_rule",
                columns: new[] { "project_id", "measurement_id" });

            migrationBuilder.CreateIndex(
                name: "ix_threshold_rule_rule_key_revision",
                schema: "alm",
                table: "threshold_rule",
                columns: new[] { "rule_key", "revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_transition_episode_id_seq",
                schema: "alm",
                table: "transition",
                columns: new[] { "episode_id", "seq" },
                unique: true);

            // ALM-SRS-14 / ALM-TC-011: hai quy tắc ACTIVE cùng phép đo + giai đoạn không được chồng lấn hiệu lực.
            migrationBuilder.Sql(@"
ALTER TABLE alm.threshold_rule
  ADD CONSTRAINT ex_threshold_rule_no_overlap EXCLUDE USING gist (
    measurement_id WITH =, (COALESCE(phase, '')) WITH =, tstzrange(effective_from, effective_to, '[)') WITH &&
  ) WHERE (status = 'ACTIVE');");

            // Vai trò ứng dụng (chỉ có trên VPS): quyền tối thiểu – không DELETE (lịch sử chỉ ghi thêm, ALM-SRS-48).
            migrationBuilder.Sql(@"
DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
    GRANT USAGE ON SCHEMA alm TO aito_app;
    GRANT SELECT, INSERT, UPDATE ON alm.threshold_rule, alm.measurement_state, alm.episode, alm.notification TO aito_app;
    GRANT SELECT, INSERT ON alm.evaluation, alm.transition, alm.read_receipt TO aito_app;
  END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE alm.threshold_rule DROP CONSTRAINT IF EXISTS ex_threshold_rule_no_overlap;");
            migrationBuilder.DropTable(
                name: "episode",
                schema: "alm");

            migrationBuilder.DropTable(
                name: "evaluation",
                schema: "alm");

            migrationBuilder.DropTable(
                name: "measurement_state",
                schema: "alm");

            migrationBuilder.DropTable(
                name: "notification",
                schema: "alm");

            migrationBuilder.DropTable(
                name: "read_receipt",
                schema: "alm");

            migrationBuilder.DropTable(
                name: "threshold_rule",
                schema: "alm");

            migrationBuilder.DropTable(
                name: "transition",
                schema: "alm");
        }
    }
}
