using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoGSM.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// D1 (R04, 16/12/2026): dự án cũ mang đúng tọa độ mặc định Hà Nội (21.0285, 105.8542 – Hồ Hoàn Kiếm) do ô tọa độ điền sẵn trước PR #23
    /// → đặt về "chưa có tọa độ" (null) để không hiện sai vị trí trên bản đồ. Chỉ sửa đúng cặp tọa độ mặc định; không chạm số liệu đo.
    /// Down không khôi phục (tọa độ mặc định không phải vị trí thật).
    /// </summary>
    [DbContext(typeof(AitoDbContext))]
    [Migration("20261216090000_DATA_002_BoToaDoMacDinh")]
    public partial class DATA_002_BoToaDoMacDinh : Migration
    {
        public const string Sql = """
            UPDATE core.project SET latitude = NULL, longitude = NULL
            WHERE abs(latitude - 21.0285) < 1e-6 AND abs(longitude - 105.8542) < 1e-6;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Sql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) { }
    }
}
