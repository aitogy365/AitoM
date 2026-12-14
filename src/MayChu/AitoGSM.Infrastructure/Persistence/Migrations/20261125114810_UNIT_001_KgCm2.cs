using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UNIT_001_KgCm2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                schema: "core",
                table: "unit",
                columns: new[] { "code", "dimension", "name_en", "name_vi", "to_si_factor", "to_si_offset" },
                values: new object[] { "kg/cm²", "pressure", "kilogram-force per square centimetre", "kilôgam lực/xentimét vuông", 98066.5, 0.0 });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "core",
                table: "unit",
                keyColumn: "code",
                keyValue: "kg/cm²");
        }
    }
}
