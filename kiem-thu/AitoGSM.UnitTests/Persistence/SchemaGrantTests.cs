using System.Text.RegularExpressions;

namespace AitoGSM.UnitTests.Persistence;

/// <summary>
/// Hồi quy lỗi triển khai 19/12/2026 (ba840cf): schema alm và geo không có quyền mặc định cho vai trò aito_app (chỉ core, ingest, auth, ops có
/// ALTER DEFAULT PRIVILEGES) → bảng mới tạo ở alm / geo mà quên GRANT thì phần mềm trên VPS báo lỗi quyền dù kiểm thử (chủ bảng) vẫn đạt.
/// Mỗi bảng CreateTable(schema: "alm"|"geo") phải có GRANT … TO aito_app ở một migration nào đó.
/// </summary>
public sealed partial class SchemaGrantTests
{
    private static readonly string[] NoDefaultGrant = ["alm", "geo", "crm", "eng"]; // crm: WEB-05 khách liên hệ (schema mới); eng: QM-13 (eng không có ALTER DEFAULT PRIVILEGES)

    [GeneratedRegex(@"CreateTable\(\s*name:\s*""(?<t>\w+)"",\s*schema:\s*""(?<s>\w+)""")]
    private static partial Regex CreateRx();

    [Fact]
    public void BangMoi_O_AlmGeo_DeuCapQuyenChoAitoApp()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AitoGSM.slnx"))) dir = dir.Parent;
        var mig = Path.Combine(dir!.FullName, "src", "MayChu", "AitoGSM.Infrastructure", "Persistence", "Migrations");
        var files = Directory.GetFiles(mig, "*.cs").Where(f => !f.EndsWith(".Designer.cs") && !f.EndsWith("ModelSnapshot.cs")).ToList();
        var all = string.Join("\n", files.Select(File.ReadAllText));
        var tables = files.SelectMany(f => CreateRx().Matches(File.ReadAllText(f)).Select(m => (s: m.Groups["s"].Value, t: m.Groups["t"].Value)))
            .Where(x => NoDefaultGrant.Contains(x.s)).Distinct().ToList();
        Assert.NotEmpty(tables);
        var missing = tables.Where(x => !Regex.IsMatch(all, $@"GRANT[^;]*\b{x.s}\.{x.t}\b[^;]*TO aito_app", RegexOptions.IgnoreCase)).Select(x => $"{x.s}.{x.t}").ToList();
        Assert.Empty(missing);
    }
}
