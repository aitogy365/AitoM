using System.Text.Json;
using System.Text.Json.Serialization;
using AitoGSM.Domain.GeoConvert;

namespace AitoGSM.Infrastructure.GeoConvert;

/// <summary>Hệ tọa độ do người dùng khai trên datum có sẵn (CRS-002: kinh tuyến trục tùy chỉnh) – luôn USER_DECLARED_UNVERIFIED.
/// TL-24: Province – tỉnh chọn từ bảng kinh tuyến trục VN-2000 (Thông tư 973/2001/TT-TCĐC); máy chủ kiểm L0 và k0 khớp bảng, tên hệ ghi rõ tỉnh.</summary>
public sealed record CustomCrsIn(string Base = "VN-2000", double CentralMeridian = 105, double ScaleFactor = 0.9999, double FalseEasting = 500000,
    double FalseNorthing = 0, double LatitudeOrigin = 0, string? Name = null, string? Province = null);

public sealed record PointIn(string Id, double X, double Y, double Xt, double Yt);

public sealed record TableIn(string? Sheet = null, int HeaderRow = 0, string Delimiter = "auto", string Encoding = "auto", string Decimal = ".",
    int IdCol = 0, int XCol = 1, int YCol = 2, int? ZCol = null);

/// <summary>
/// Đặc tả tác vụ (ICD TransformSpec + tùy chọn đầu ra). Tọa độ phẳng: X = Đông (Easting), Y = Bắc (Northing) như CAD;
/// hồ sơ Việt Nam gọi X là Bắc – giao diện ghi rõ "Đông (E)" và "Bắc (N)".
/// </summary>
public sealed record GcSpecIn
{
    public string SchemaVersion { get; init; } = "1";
    public string Mode { get; init; } = GcModes.Rigid2D;
    public string? SourceCrs { get; init; }
    public string? TargetCrs { get; init; }
    public CustomCrsIn? CustomSource { get; init; }
    public CustomCrsIn? CustomTarget { get; init; }
    public string? DatumOperation { get; init; }
    public double OriginX { get; init; }
    public double OriginY { get; init; }
    public double TranslateX { get; init; }
    public double TranslateY { get; init; }
    public double RotationDegrees { get; init; }
    public string RotationConvention { get; init; } = "CCW";
    public double Scale { get; init; } = 1;
    /// <summary>Xác định tham số RIGID/SIMILARITY từ cặp điểm (bình phương nhỏ nhất) thay vì nhập trực tiếp.</summary>
    public bool FitFromPoints { get; init; }
    public List<PointIn>? ControlPoints { get; init; }
    /// <summary>Điểm kiểm tra ĐỘC LẬP – không tham gia xác định tham số (CRS-006).</summary>
    public List<PointIn>? CheckPoints { get; init; }
    /// <summary>KEEP: giữ Z bản vẽ/bảng nguyên vẹn (mặc định, không đổi cao độ – CRS-007) · DROP: bỏ Z ở đầu ra KML/bảng.</summary>
    public string ElevationPolicy { get; init; } = "KEEP";
    /// <summary>KML: clampToGround (mặc định) hay absolute (chỉ khi đã khai hệ cao độ).</summary>
    public string KmlAltitudeMode { get; init; } = "clampToGround";
    public string? VerticalDatum { get; init; }
    public double GeometryToleranceM { get; init; } = 0.001;
    public string UnsupportedPolicy { get; init; } = GcPolicy.BlockJob;
    public List<string> Outputs { get; init; } = [];
    /// <summary>Đơn vị tọa độ của bản vẽ nguồn: auto (theo INSUNITS) | m | mm | cm | dm | km | ft.</summary>
    public string DrawingUnit { get; init; } = "auto";
    /// <summary>Đơn vị bản vẽ đích khi tạo DWG từ KML/bảng.</summary>
    public string TargetDrawingUnit { get; init; } = "m";
    public TableIn? Table { get; init; }
    public bool Labels { get; init; } = true;
    public bool IncludeTexts { get; init; } = true;
    public bool IncludeBlocks { get; init; } = true;
    /// <summary>Thêm cột kinh độ/vĩ độ WGS84 vào bảng kết quả (cần hệ tọa độ đích xác định).</summary>
    public bool AddLonLat { get; init; }
    public List<string> Confirmed { get; init; } = [];

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
}

/// <summary>Định dạng hỗ trợ theo phần mở rộng.</summary>
public static class GcFormats
{
    public static readonly string[] Inputs = ["dwg", "dxf", "kml", "kmz", "csv", "txt", "xlsx"];
    public static readonly string[] Outputs = ["dwg", "dxf", "kml", "kmz", "csv", "xlsx"];
    public static string? FromName(string name)
    {
        var ext = Path.GetExtension(name).TrimStart('.').ToLowerInvariant();
        return Inputs.Contains(ext) ? ext : null;
    }
    public static bool IsCad(string f) => f is "dwg" or "dxf";
    public static bool IsKml(string f) => f is "kml" or "kmz";
    public static bool IsTable(string f) => f is "csv" or "txt" or "xlsx";

    /// <summary>Đầu ra hợp lệ theo đầu vào (FR-002).</summary>
    public static string[] AllowedOutputs(string input) => input switch
    {
        "dwg" or "dxf" => ["dwg", "dxf", "kml", "kmz", "csv", "xlsx"],
        "kml" or "kmz" => ["dwg", "dxf", "csv", "xlsx"],
        _ => ["csv", "xlsx", "kml", "kmz", "dwg", "dxf"],
    };

    public static double? Unit(string u) => u switch { "m" => 1, "mm" => 0.001, "cm" => 0.01, "dm" => 0.1, "km" => 1000, "ft" => 0.3048, _ => null };
}
