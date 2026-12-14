namespace AitoMonitoring.Infrastructure.Persistence;

/// <summary>
/// Danh mục đơn vị gốc – CHỈ các đơn vị SI/thông dụng có hệ số quy đổi theo định nghĩa chuẩn (BIPM SI),
/// không phụ thuộc hãng thiết bị. Đơn vị riêng của hãng (vd. "digit" của cảm biến dây rung) KHÔNG gieo ở đây –
/// chỉ bổ sung khi có tài liệu nguồn đã xác minh (lệnh giao: không hard-code thông số hãng chưa kiểm chứng).
/// Thứ nguyên dùng mã tiếng Anh ngắn (mã kỹ thuật).
/// </summary>
public static class UnitSeed
{
    public static readonly Unit[] All =
    [
        U("Hz", "frequency", "héc", "hertz"),
        U("kHz", "frequency", "kilôhéc", "kilohertz", 1e3),
        U("s", "time", "giây", "second"),
        U("K", "temperature", "kelvin", "kelvin"),
        U("°C", "temperature", "độ C", "degree Celsius", 1, 273.15),
        U("Pa", "pressure", "pascal", "pascal"),
        U("kPa", "pressure", "kilôpascal", "kilopascal", 1e3),
        U("MPa", "pressure", "mêgapascal", "megapascal", 1e6),
        U("bar", "pressure", "bar", "bar", 1e5),
        // kgf/cm² (thường ghi kg/cm²): 1 kgf = 9,80665 N (CGPM 1901) → 98 066,5 Pa – chủ dự án yêu cầu 25/11/2026
        U("kg/cm²", "pressure", "kilôgam lực/xentimét vuông", "kilogram-force per square centimetre", 98066.5),
        U("m", "length", "mét", "metre"),
        U("cm", "length", "xentimét", "centimetre", 1e-2),
        U("mm", "length", "milimét", "millimetre", 1e-3),
        U("N", "force", "niutơn", "newton"),
        U("kN", "force", "kilôniutơn", "kilonewton", 1e3),
        U("V", "voltage", "vôn", "volt"),
        U("mV", "voltage", "milivôn", "millivolt", 1e-3),
        U("A", "current", "ampe", "ampere"),
        U("mA", "current", "miliampe", "milliampere", 1e-3),
        U("µA", "current", "micrôampe", "microampere", 1e-6),
        U("Ω", "resistance", "ôm", "ohm"),
        U("kΩ", "resistance", "kilôôm", "kiloohm", 1e3),
        U("µε", "strain", "micrô biến dạng", "microstrain", 1e-6),
        U("rad", "angle", "radian", "radian"),
        U("°", "angle", "độ (góc)", "degree (angle)", Math.PI / 180),
        U("1", "dimensionless", "không thứ nguyên", "dimensionless"),
        U("%", "dimensionless", "phần trăm", "percent", 1e-2),
        U("m3/s", "flow", "mét khối/giây", "cubic metre per second"),
        U("L/s", "flow", "lít/giây", "litre per second", 1e-3),
    ];

    private static Unit U(string code, string dim, string vi, string en, double factor = 1, double offset = 0) =>
        new() { Code = code, Dimension = dim, NameVi = vi, NameEn = en, ToSiFactor = factor, ToSiOffset = offset };
}
