using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace AitoMonitoring.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class G3_002_SoDangKyCongThuc : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "barometer_at_zero",
                schema: "eng",
                table: "zero_reading",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "barometer_unit",
                schema: "eng",
                table: "zero_reading",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "zero_kind",
                schema: "eng",
                table: "zero_reading",
                type: "text",
                nullable: false,
                defaultValue: "FIELD");

            migrationBuilder.AddColumn<JsonDocument>(
                name: "coefficient_units",
                schema: "eng",
                table: "calibration_version",
                type: "jsonb",
                nullable: true);

            migrationBuilder.UpdateData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "BGK_4500SV",
                column: "allowed_methods",
                value: new[] { "VW_BGK_LINEAR", "VW_BGK_POLY2", "VW_LINEAR", "VW_POLY2" });

            migrationBuilder.UpdateData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "GEOSITER_VW_CRACK",
                column: "allowed_methods",
                value: new[] { "VW_GEOSITER_CRACK_LINEAR", "VW_LINEAR", "VW_POLY2" });

            migrationBuilder.InsertData(
                schema: "eng",
                table: "sensor_profile",
                columns: new[] { "code", "allowed_methods", "manufacturer", "model_code", "notes", "sensor_group", "source_doc", "status", "verification_level" },
                values: new object[,]
                {
                    { "ANALOG_4_20MA", new[] { "ANALOG_CURRENT_4_20" }, "Nhiều hãng", "Transmitter 4–20 mA", "4 mA không mặc nhiên là 0 kỹ thuật; lỗi vòng theo NAMUR NE43 hoặc dải hãng.", "ANALOG", "SENSOR_ENGINE R01 F-024", "VERIFIED", 2 },
                    { "ANALOG_VOLTAGE", new[] { "ANALOG_VOLTAGE" }, "Nhiều hãng", "Transmitter điện áp", "Kiểm chuỗi đơn vị mV/V.", "ANALOG", "SENSOR_ENGINE R01 F-025", "VERIFIED", 2 },
                    { "ENCARDIO_EDS20V", new[] { "VW_LINEAR" }, "Encardio Rite", "EDS-20V-E Strain Gauge", "GF theo Hz² → DigitScale = 1; theo digit → mặc định.", "VW-SG", "SENSOR_ENGINE R01 F-020", "VERIFIED", 2 },
                    { "ENCARDIO_ELC31V", new[] { "VW_LINEAR", "VW_POLY2" }, "Encardio Rite", "ELC-31V Load Cell", "Hệ số theo hồ sơ AITOGY thiết lập.", "VW-LC", "SENSOR_ENGINE R01 F-023", "VERIFIED", 2 },
                    { "ENCARDIO_EPP30V", new[] { "VW_LINEAR", "VW_POLY2" }, "Encardio Rite", "EPP-30V Piezometer", "Hệ số theo hồ sơ AITOGY thiết lập.", "VW-PZ", "SENSOR_ENGINE R01 F-022", "VERIFIED", 2 },
                    { "GEOKON_4000", new[] { "VW_LINEAR", "VW_CONCRETE_STRAIN" }, "Geokon", "4000/4050 VW Strain Gauge", "Số đọc theo chế độ hãng → đặt DigitScale cho đúng; CF2 theo bê tông thực tế.", "VW-SG", "SENSOR_ENGINE R01 F-006/007 (Geokon 4000 manual)", "VERIFIED", 2 },
                    { "GEOKON_4420", new[] { "VW_GEOKON_4420_KR", "VW_LINEAR", "VW_POLY2" }, "Geokon", "4420 Crackmeter", "M, B theo dải hành trình model.", "VW-JM", "SENSOR_ENGINE R01 F-009/010/011 (Geokon 4420 manual)", "VERIFIED", 2 },
                    { "GEOKON_4500", new[] { "VW_LINEAR", "VW_POLY2" }, "Geokon", "4500 VW Piezometer", "Khí áp UNVENTED_DELTA cho loại kín; vented không trừ.", "VW-PZ", "SENSOR_ENGINE R01 F-002/003/004 (Geokon 4500 manual)", "VERIFIED", 2 },
                    { "GEOKON_4800", new[] { "VW_LINEAR", "VW_POLY2" }, "Geokon", "4800 Earth Pressure Cell", "Áp lực tổng; không tự suy ra áp lực hữu hiệu.", "VW-EP", "SENSOR_ENGINE R01 F-005 (Geokon 4800 manual)", "VERIFIED", 2 },
                    { "GEOSITER_EP", new[] { "VW_LINEAR_KB" }, "Geositer", "Earth Pressure Cell", "Nhãn K/b theo chứng chỉ; đơn vị b theo chứng chỉ.", "VW-EP", "SENSOR_ENGINE R01 F-014", "VERIFIED", 2 },
                    { "GEOSITER_GS_P01", new[] { "VW_LINEAR", "VW_POLY2" }, "Geositer", "GS-P01 Piezometer", "Tuyến tính và đa thức loại trừ nhau (SE-ICD-021).", "VW-PZ", "SENSOR_ENGINE R01 F-012/013", "VERIFIED", 2 },
                    { "GEOSITER_RSM01", new[] { "VW_LINEAR_KB_REVERSED" }, "Geositer", "GS-RSM01 Rebar Strain Meter", "Lực dọc N = K(F0−Fi)+b(Ti−T0) – chiều ngược; ứng suất cần diện tích thực.", "VW-RB", "SENSOR_ENGINE R01 F-017", "VERIFIED", 2 },
                    { "GEOSITER_SG02", new[] { "VW_LINEAR" }, "Geositer", "GS-SG02 Embedment Strain Gauge", null, "VW-SG", "SENSOR_ENGINE R01 F-016", "VERIFIED", 2 },
                    { "GEOSITER_VWJM01", new[] { "VW_LINEAR", "VW_POLY2" }, "Geositer", "GS-VWJM01 Joint Meter", null, "VW-JM", "SENSOR_ENGINE R01 F-015", "VERIFIED", 2 },
                    { "THERMISTOR_SH", new[] { "THERMISTOR_SH" }, "Nhiều hãng", "Thermistor (Steinhart-Hart)", "A/B/C đúng loại nhiệt điện trở; datalogger đã trả °C thì không dùng.", "THERMISTOR", "SENSOR_ENGINE R01 F-021", "VERIFIED", 2 }
                });

            migrationBuilder.InsertData(
                schema: "core",
                table: "unit",
                columns: new[] { "code", "dimension", "name_en", "name_vi", "to_si_factor", "to_si_offset" },
                values: new object[,]
                {
                    { "kΩ", "resistance", "kiloohm", "kilôôm", 1000.0, 0.0 },
                    { "µA", "current", "microampere", "micrôampe", 9.9999999999999995E-07, 0.0 },
                    { "µε", "strain", "microstrain", "micrô biến dạng", 9.9999999999999995E-07, 0.0 },
                    { "Ω", "resistance", "ohm", "ôm", 1.0, 0.0 }
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_zero_barometer",
                schema: "eng",
                table: "zero_reading",
                sql: "(barometer_at_zero IS NULL) = (barometer_unit IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_zero_kind",
                schema: "eng",
                table: "zero_reading",
                sql: "zero_kind IN ('FACTORY','FIELD')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_zero_barometer",
                schema: "eng",
                table: "zero_reading");

            migrationBuilder.DropCheckConstraint(
                name: "ck_zero_kind",
                schema: "eng",
                table: "zero_reading");

            migrationBuilder.DeleteData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "ANALOG_4_20MA");

            migrationBuilder.DeleteData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "ANALOG_VOLTAGE");

            migrationBuilder.DeleteData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "ENCARDIO_EDS20V");

            migrationBuilder.DeleteData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "ENCARDIO_ELC31V");

            migrationBuilder.DeleteData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "ENCARDIO_EPP30V");

            migrationBuilder.DeleteData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "GEOKON_4000");

            migrationBuilder.DeleteData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "GEOKON_4420");

            migrationBuilder.DeleteData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "GEOKON_4500");

            migrationBuilder.DeleteData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "GEOKON_4800");

            migrationBuilder.DeleteData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "GEOSITER_EP");

            migrationBuilder.DeleteData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "GEOSITER_GS_P01");

            migrationBuilder.DeleteData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "GEOSITER_RSM01");

            migrationBuilder.DeleteData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "GEOSITER_SG02");

            migrationBuilder.DeleteData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "GEOSITER_VWJM01");

            migrationBuilder.DeleteData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "THERMISTOR_SH");

            migrationBuilder.DeleteData(
                schema: "core",
                table: "unit",
                keyColumn: "code",
                keyValue: "kΩ");

            migrationBuilder.DeleteData(
                schema: "core",
                table: "unit",
                keyColumn: "code",
                keyValue: "µA");

            migrationBuilder.DeleteData(
                schema: "core",
                table: "unit",
                keyColumn: "code",
                keyValue: "µε");

            migrationBuilder.DeleteData(
                schema: "core",
                table: "unit",
                keyColumn: "code",
                keyValue: "Ω");

            migrationBuilder.DropColumn(
                name: "barometer_at_zero",
                schema: "eng",
                table: "zero_reading");

            migrationBuilder.DropColumn(
                name: "barometer_unit",
                schema: "eng",
                table: "zero_reading");

            migrationBuilder.DropColumn(
                name: "zero_kind",
                schema: "eng",
                table: "zero_reading");

            migrationBuilder.DropColumn(
                name: "coefficient_units",
                schema: "eng",
                table: "calibration_version");

            migrationBuilder.UpdateData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "BGK_4500SV",
                column: "allowed_methods",
                value: new[] { "VW_BGK_LINEAR", "VW_BGK_POLY2" });

            migrationBuilder.UpdateData(
                schema: "eng",
                table: "sensor_profile",
                keyColumn: "code",
                keyValue: "GEOSITER_VW_CRACK",
                column: "allowed_methods",
                value: new[] { "VW_GEOSITER_CRACK_LINEAR" });
        }
    }
}
