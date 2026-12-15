using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoGSM.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DATA_001_GhiChuHoSoAdl200a : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                schema: "core",
                table: "device_profile",
                keyColumn: "code",
                keyValue: "ACE_ADL200A_R01",
                column: "notes",
                value: "Lệnh ASCII >>?1,ID,MEA; máy chủ gửi lệnh ACE qua MQTT TLS, USR-M100 truyền trong suốt (QĐ 26/11/2026). Giờ đo = giờ logger, máy chủ đọc (GTT) và chỉnh khi lệch > 2 s (STT). Chỉ lệnh đo và đọc/chỉnh giờ – không ghi cấu hình logger.");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                schema: "core",
                table: "device_profile",
                keyColumn: "code",
                keyValue: "ACE_ADL200A_R01",
                column: "notes",
                value: "Lệnh ASCII >>?1,ID,MEA; qua gateway WECON (phương án B, 25/11). Giờ = giờ mốc gateway đã hiệu chỉnh theo máy chủ. Chỉ lệnh đo – không lệnh ghi.");
        }
    }
}
