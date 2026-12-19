using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AitoGSM.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Sửa sót của GD2_001 / DRW_002 (phát hiện khi triển khai ba840cf 19/12/2026): schema alm và geo KHÔNG có quyền mặc định cho vai trò ứng dụng
    /// aito_app → bảng mới phải cấp quyền tường minh (như DRW_001). Phiếu kiểm tra hiện trường chỉ ghi thêm (không UPDATE/DELETE).
    /// Đã cấp tay trên VPS kiểm thử – lệnh GRANT lặp lại vô hại.
    /// </summary>
    public partial class GD5_001_QuyenBangMoi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
                    GRANT SELECT, INSERT ON alm.field_check TO aito_app;
                    GRANT SELECT, INSERT, UPDATE ON geo.monitoring_line TO aito_app;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'aito_app') THEN
                    REVOKE ALL ON alm.field_check, geo.monitoring_line FROM aito_app;
                  END IF;
                END $$;
                """);
        }
    }
}
