using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PERF_001_ChiMucSoMauTheoPhepDo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_sample_ledger_measurement",
                schema: "ingest",
                table: "sample_ledger",
                columns: new[] { "measurement_id", "status", "measured_at" })
                .Annotation("Npgsql:IndexInclude", new[] { "server_received_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_sample_ledger_measurement",
                schema: "ingest",
                table: "sample_ledger");
        }
    }
}
