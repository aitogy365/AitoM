using AitoMonitoring.Domain.Tools;

namespace AitoMonitoring.Infrastructure.BaoCao;

// =====================================================================================
// Tools "Đập – hồ chứa" dùng lõi Dam Safe với số liệu nhập tay (chủ dự án 30/11/2026): một KHUÔN ĐẦU RA chung cho 5 thẻ
// (HST, Thấm & đẩy nổi, Ổn định trọng lực, Khe & biến dạng nhiệt, FEM 2D / vòm 3D) – giao diện và báo cáo PDF/Word/Excel trình bày giống nhau, tường minh:
// thông số nhập → chỉ số chính → phương trình + ký hiệu → kết luận bằng lời → bảng → đồ thị → ghi chú.
// =====================================================================================

public sealed record DsKpi(string Label, string Value, string Cls = "");
public sealed record DsTable(string Title, List<string> Columns, List<object?[]> Rows, List<int> Numeric, string? Note = null);
/// <summary>Chuỗi đồ thị: điểm [x, y]; đồ thị thời gian thì x = mili-giây Unix.</summary>
public sealed record DsSeries(string Label, List<double[]> Points, bool Dashed = false, bool Markers = false);
/// <summary>Kind: time | xy. Equal = trục x, y cùng tỉ lệ (mặt cắt hình học).</summary>
public sealed record DsChart(string Title, string Kind, string XName, string YName, string Unit, List<DsSeries> Series, string? Note = null, bool Equal = false);
public sealed record DsMesh(double[] X, double[] Y, int[][] Tri, double[] Value, string Label, string Unit);

public sealed record DsOut(string Tool, string Title, string Status, string StatusLabel, List<string[]> Inputs, List<DsKpi> Kpis, string? Equation, List<string> Defs,
    List<string> Summary, List<DsTable> Tables, List<DsChart> Charts, List<string> Notes)
{
    public DsMesh? Mesh { get; init; }
}

public static partial class ToolReportBuilder
{
    /// <summary>Báo cáo chung cho các thẻ Tools dùng lõi Dam Safe – cùng nội dung với giao diện.</summary>
    public static ReportDocument DamSafeTool(DsOut o, string name, DateTimeOffset now, string? promo)
    {
        var secs = new List<ReportSection>
        {
            Sec("THONG_TIN", L("Thông số nhập", "Input data"), Kv([(L("Đối tượng", "Object"), Obj(name)), (L("Trạng thái kết quả", "Result status"), o.StatusLabel),
                .. o.Inputs.Where(x => x.Length >= 2).Select(x => (x[0], x[1]))])),
        };
        var concl = new List<Block>();
        if (o.Kpis.Count > 0) concl.Add(Kv([.. o.Kpis.Select(k => (k.Label, k.Value))]));
        if (o.Equation is { Length: > 0 } eq) { concl.Add(Para(L("Phương trình / hàm số (hệ số đã tính):", "Equation / function (computed coefficients):"))); concl.Add(Para(eq)); }
        if (o.Defs.Count > 0) concl.Add(Kv([.. o.Defs.Select((d, i) => (i == 0 ? L("Ký hiệu", "Symbols") : "", d))]));
        if (o.Summary.Count > 0) concl.Add(new TableBlock(L("Kết luận", "Conclusions"), [L("STT", "No."), L("Nội dung", "Statement")], [.. o.Summary.Select((x, i) => new object?[] { (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), x })], []));
        secs.Add(Sec("KET_LUAN", L("Kết quả – tóm tắt dễ hiểu", "Results – plain summary"), [.. concl]));
        if (o.Tables.Count > 0)
            secs.Add(Sec("BANG", L("Bảng tính", "Calculation tables"), [.. o.Tables.Select(t => (Block)new TableBlock(t.Title, t.Columns, t.Rows, t.Numeric, t.Note))]));
        if (o.Charts.Count > 0)
            secs.Add(Sec("BIEU_DO", L("Đồ thị", "Charts"), [.. o.Charts.Where(c => c.Series.Count > 0).Select(ToChart)]));
        secs.Add(Sec("GHI_CHU", L("Ghi chú", "Notes"), [.. o.Notes.Select(n => (Block)new ParagraphBlock(n, "note")), Expert()]));
        return Doc("TOOLS_" + o.Tool.ToUpperInvariant().Replace('-', '_'), o.Title, name, now, secs, promo);
    }

    private static Block ToChart(DsChart c)
    {
        ChartPoint P(double[] p) => c.Kind == "time" ? new ChartPoint(DateTimeOffset.FromUnixTimeMilliseconds((long)p[0]), double.IsFinite(p[1]) ? p[1] : null)
            : ChartPoint.Num(p[0], double.IsFinite(p[1]) ? p[1] : null);
        var first = c.Series[0];
        return new ChartBlock(c.Title, c.Unit, first.Label, [.. first.Points.Select(P)], c.Note)
        {
            YName = c.YName, XName = c.Kind == "xy" ? c.XName : null, Markers = first.Markers,
            Extra = [.. c.Series.Skip(1).Select(s => new ChartExtraSeries(s.Label, [.. s.Points.Select(P)], s.Dashed))],
        };
    }
}
