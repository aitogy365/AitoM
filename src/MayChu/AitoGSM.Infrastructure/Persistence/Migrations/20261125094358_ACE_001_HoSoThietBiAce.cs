using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ACE_001_HoSoThietBiAce : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                schema: "core",
                table: "device_profile",
                columns: new[] { "code", "approval_status", "clock_policy", "interface_type", "manufacturer", "min_cycle_seconds", "model_code", "notes", "source_doc", "spec_version" },
                values: new object[] { "ACE_ADL200A_R01", "APPROVED", "SOURCE_CLOCK", "ASCII_SERIAL", "ACE Instrument", 300, "ADL-200A", "Lệnh ASCII >>?1,ID,MEA; qua gateway WECON (phương án B, 25/11). Giờ = giờ mốc gateway đã hiệu chỉnh theo máy chủ. Chỉ lệnh đo – không lệnh ghi.", "ADL-200A Specifications, Commands / Protocol (EN); Smart Logger ADL-200A manual – Documents/rfcode/ACE", "R01" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "core",
                table: "device_profile",
                keyColumn: "code",
                keyValue: "ACE_ADL200A_R01");
        }
    }
}
