using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AitoGSM.IntegrationTests.Access;

/// <summary>
/// Tools – lõi Dam Safe với số liệu nhập tay (chủ dự án 30/11/2026): HST-2, Thấm & đẩy nổi, Ổn định trọng lực + nêm vai, Khe & biến dạng nhiệt + bất thường,
/// FEM 2D / vòm 3D. Không đăng nhập, không lưu; khuôn đầu ra chung (chỉ số, phương trình, kết luận, bảng, đồ thị); báo cáo PDF. Số liệu GIẢ ĐỊNH có đáp án.
/// </summary>
public sealed class DsToolsApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private HttpClient Client()
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        c.DefaultRequestHeaders.Add("X-Aito-Csrf", "1");
        return c;
    }
    private static readonly DateTimeOffset T0 = new(2024, 1, 1, 0, 0, 0, TimeSpan.FromHours(7));
    private static double H(int d) => 150 + 8 * Math.Sin(2 * Math.PI * (d - 60) / 365.2425);

    private static async Task<JsonElement> Ok(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }
    private static void Shape(JsonElement j)
    {
        foreach (var k in new[] { "tool", "title", "status", "statusLabel", "inputs", "kpis", "defs", "summary", "tables", "charts", "notes" }) Assert.True(j.TryGetProperty(k, out _), k);
        Assert.True(j.GetProperty("summary").GetArrayLength() >= 1);
    }

    [PostgresFact]
    public async Task Hst_Seepage_Stability_Thermal_Fem_VaBaoCao()
    {
        var c = Client();
        // ---- HST: y = 3 + 6·z + mùa + xu thế, đo 3 ngày/lần trong 2 năm
        var hst = new
        {
            name = "Con lắc P1 (giả định)", unit = "mm", horizonDays = 180, scenario = "REPEAT_YEAR",
            rows = Enumerable.Range(0, 244).Select(i => { var d = 3 * i; var h = H(d); var z = (158 - h) / 16;
                return new { t = T0.AddDays(d), h, y = 3 + 6 * z + 1.2 * Math.Sin(2 * Math.PI * d / 365.2425) + 0.004 * d + 0.05 * Math.Sin(i * 1.3) }; }),
        };
        var jh = await Ok(await c.PostAsJsonAsync("/api/v1/tools/ds/hst", hst)); Shape(jh);
        Assert.StartsWith("y = ", jh.GetProperty("equation").GetString());
        Assert.True(jh.GetProperty("charts").GetArrayLength() >= 3);

        // ---- Thấm: đầu đo + gradient + đẩy nổi (thực đo cao hơn thiết kế) + lưu lượng tăng ở cùng cột nước + hàng thoát nước suy giảm
        var seep = new
        {
            name = "Mặt cắt B (giả định)",
            piezos = new[] { new { code = "PZ1", pressureKpa = 300.0, tipElevation = (double?)100.0, absolute = false, zone = "NEN", x = (double?)10.0 }, new { code = "PZ2", pressureKpa = 200.0, tipElevation = (double?)100.0, absolute = false, zone = "NEN", x = (double?)25.0 } },
            pairs = new[] { new { a = "PZ1", b = "PZ2", lengthM = 15.0 } },
            uplift = new { baseLength = 40.0, hUp = 50.0, hDown = 5.0, drainX = 8.0, drainEfficiency = 0.6, points = Array.Empty<object>(), fromPiezos = true },
            flow = Enumerable.Range(0, 60).Select(i => { var dh = 45 + 5 * Math.Sin(i / 5.0); return new { t = T0.AddDays(10 * i), q = 2.0 * Math.Pow(dh, 1.2) * (1 + 0.0005 * 10 * i), deltaH = dh }; }),
            drain = Enumerable.Range(0, 60).Select(i => { var up = 150.0 + (i % 2); return new { t = T0.AddDays(10 * i), hUp = up, hDrain = 110 + 0.4 * i * (i > 40 ? 1 : 0), hDown = 105.0 }; }),
            erosion = new { flowRising = (bool?)true, gradientRising = (bool?)null, deformation = (bool?)false, turbid = false, sinkhole = false },
        };
        var js = await Ok(await c.PostAsJsonAsync("/api/v1/tools/ds/seepage", seep)); Shape(js);
        Assert.Contains(js.GetProperty("tables").EnumerateArray(), t => t.GetProperty("title").GetString()!.Contains("Gradient"));
        Assert.Contains(js.GetProperty("summary").EnumerateArray(), s => s.GetString()!.Contains("LỚN HƠN thiết kế"));

        // ---- Ổn định: mặt cắt tam giác + đỉnh, 3 tổ hợp, nêm vai
        var stab = new
        {
            name = "Đập trọng lực (giả định)", unitWeight = 24.0, cohesionKpa = 300.0, frictionDeg = 45.0, drainX = 8.0, drainEfficiency = 0.6,
            polygon = new[] { new { x = 0.0, y = 0.0 }, new { x = 40.0, y = 0.0 }, new { x = 5.0, y = 50.0 }, new { x = 0.0, y = 50.0 } },
            cases = new[] { new { code = "MNDBT", name = "Mực nước dâng bình thường", hUp = 45.0, hDown = 5.0, kh = 0.0, siltHeight = 0.0, siltFluid = 0.0, requiredFs = (double?)3.0 },
                            new { code = "LU", name = "Lũ kiểm tra", hUp = 49.0, hDown = 8.0, kh = 0.0, siltHeight = 0.0, siltFluid = 0.0, requiredFs = (double?)2.0 },
                            new { code = "DD", name = "Động đất", hUp = 45.0, hDown = 5.0, kh = 0.1, siltHeight = 0.0, siltFluid = 0.0, requiredFs = (double?)1.3 } },
            wedge = new { f = new[] { 1000.0, 200.0, -3000.0 }, n1 = new[] { 0.5, 0.0, 0.866 }, n2 = new[] { -0.3, 0.6, 0.74 }, a1 = 100.0, a2 = 80.0, c1 = 50.0, phi1 = 40.0, c2 = 50.0, phi2 = 40.0, requiredFs = (double?)1.5 },
        };
        var jst = await Ok(await c.PostAsJsonAsync("/api/v1/tools/ds/stability", stab)); Shape(jst);
        Assert.Equal(3, jst.GetProperty("tables")[0].GetProperty("rows").GetArrayLength());

        // ---- Khe + biến dạng + bất thường
        var th = new
        {
            name = "Khe JM-4 (giả định)", eGpa = 25.0, poisson = 0.2, alphaPerC = 1e-5, creep = 1.5, rebarEsGpa = 200.0, rebarFyMpa = 400.0,
            joint = Enumerable.Range(0, 120).Select(i => { var temp = 22 + 8 * Math.Sin(2 * Math.PI * 5 * i / 365.2425); return new { t = T0.AddDays(5 * i), w = 1.0 - 0.05 * temp + 0.6 * 5 * i / 365.2425, temp }; }),
            strains = new[] { new { code = "SG-1", totalMicro = 120.0, deltaT = 8.0, noStressMicro = (double?)85.0 }, new { code = "SG-2", totalMicro = -60.0, deltaT = -4.0, noStressMicro = (double?)null } },
            series = Enumerable.Range(0, 80).Select(i => new { t = T0.AddDays(i), v = 10 + 0.01 * i + (i == 50 ? 3.0 : 0) }),
        };
        var jt = await Ok(await c.PostAsJsonAsync("/api/v1/tools/ds/thermal", th)); Shape(jt);
        Assert.Contains("·T", jt.GetProperty("equation").GetString());

        // ---- FEM mặt cắt 2D + vòm 3D
        var fem = new
        {
            name = "Mặt cắt A (giả định)", mode = "SECTION", meshSize = 3.0, eGpa = 25.0, poisson = 0.2, alphaPerC = 1e-5, unitWeight = 24.0, waterUp = (double?)45.0, waterDown = (double?)5.0, gravity = true,
            polygon = new[] { new { x = 0.0, y = 0.0 }, new { x = 40.0, y = 0.0 }, new { x = 5.0, y = 50.0 }, new { x = 0.0, y = 50.0 } },
            temps = new[] { new { x = 5.0, y = 10.0, t = 28.0 }, new { x = 20.0, y = 10.0, t = 30.0 } }, tRef = (double?)21.0,
            extradosRadius = 0.0, halfAngleDeg = 0.0, height = 0.0, thicknessBase = 0.0, thicknessCrest = 0.0, waterDepth = 0.0, deltaT = 0.0, selfWeight = false,
        };
        var jf = await Ok(await c.PostAsJsonAsync("/api/v1/tools/ds/fem", fem)); Shape(jf);
        Assert.Equal(JsonValueKind.Object, jf.GetProperty("mesh").ValueKind);
        var arch = new
        {
            name = "Vòm (giả định)", mode = "ARCH", meshSize = 0.0, eGpa = 25.0, poisson = 0.2, alphaPerC = 1e-5, unitWeight = 24.0, waterUp = (double?)null, waterDown = (double?)null, gravity = false,
            polygon = Array.Empty<object>(), temps = Array.Empty<object>(), tRef = (double?)null,
            extradosRadius = 100.0, halfAngleDeg = 50.0, height = 60.0, thicknessBase = 10.0, thicknessCrest = 4.0, waterDepth = 55.0, deltaT = 0.0, selfWeight = true,
        };
        var ja = await Ok(await c.PostAsJsonAsync("/api/v1/tools/ds/fem", arch)); Shape(ja);
        Assert.Equal("VALID", ja.GetProperty("status").GetString());

        // ---- báo cáo PDF và Word cho khách vãng lai (TR-02: Word / Excel mở cho mọi bậc)
        var pdf = await c.PostAsJsonAsync("/api/v1/tools/ds/stability/report?format=pdf", stab);
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.True((await pdf.Content.ReadAsByteArrayAsync()).Length > 5_000);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/v1/tools/ds/hst/report?format=docx", hst)).StatusCode);
        // thiếu số liệu → 422
        Assert.Equal((HttpStatusCode)422, (await c.PostAsJsonAsync("/api/v1/tools/ds/seepage", new { name = "x" })).StatusCode);
    }

    [PostgresFact] // 03/12/2026 (bộ kiểm thử Tools R01, ca A2-04/A2-06): chỉ nhập lưu lượng HOẶC chỉ nhập hàng thoát nước từng bị báo "Chưa nhập số liệu nào"
    public async Task Seepage_ChiLuuLuong_HoacChiGieng_KhongBaoThieuSoLieu()
    {
        var c = Client();
        var flow = new { flow = Enumerable.Range(0, 60).Select(i => { var dh = 45 + 5 * Math.Sin(i / 5.0); return new { t = T0.AddDays(10 * i), q = 2.0 * Math.Pow(dh, 1.2), deltaH = dh }; }) };
        var jf = await Ok(await c.PostAsJsonAsync("/api/v1/tools/ds/seepage", flow)); Shape(jf);
        Assert.StartsWith("Q = 2,0000", jf.GetProperty("equation").GetString());
        var drain = new { drain = Enumerable.Range(0, 60).Select(i => new { t = T0.AddDays(10 * i), hUp = 150.0 + (i % 2), hDrain = 110 + (i > 40 ? 0.4 * (i - 40) : 0), hDown = 105.0 }) };
        Shape(await Ok(await c.PostAsJsonAsync("/api/v1/tools/ds/seepage", drain)));
    }

    [PostgresFact] // TL-01 (22/12/2026): ứng suất CST theo PHẦN TỬ – báo cáo từng đọc bằng chỉ số NÚT → σy đáy sai dấu (+0,08 thay vì −0,57 MPa tại x = 4 m), tọa độ điểm cực trị sai
    public async Task Fem2D_UngSuatTheoPhanTu_DayDapLaNen_ToaDoCucTriDung()
    {
        var c = Client();
        var fem = new
        {
            name = "Đập tam giác (giả định)", mode = "SECTION", meshSize = 2.0, eGpa = 25.0, poisson = 0.2, alphaPerC = 1e-5, unitWeight = 24.0, waterUp = (double?)45.0, waterDown = (double?)null, gravity = true,
            polygon = new[] { new { x = 0.0, y = 0.0 }, new { x = 40.0, y = 0.0 }, new { x = 0.0, y = 50.0 } },
            temps = Array.Empty<object>(), tRef = (double?)null,
            extradosRadius = 0.0, halfAngleDeg = 0.0, height = 0.0, thicknessBase = 0.0, thicknessCrest = 0.0, waterDepth = 0.0, deltaT = 0.0, selfWeight = false,
        };
        var j = await Ok(await c.PostAsJsonAsync("/api/v1/tools/ds/fem", fem)); Shape(j);
        Assert.Equal("VALID", j.GetProperty("status").GetString());
        var mesh = j.GetProperty("mesh");
        Assert.Equal(mesh.GetProperty("tri").GetArrayLength(), mesh.GetProperty("value").GetArrayLength()); // tô màu theo phần tử
        // đồ thị σy dọc đáy: tại x ≈ 4 m là NÉN
        var pts = j.GetProperty("charts")[0].GetProperty("series")[0].GetProperty("points").EnumerateArray().Select(p => (X: p[0].GetDouble(), Y: p[1].GetDouble())).ToList();
        var at4 = pts.OrderBy(p => Math.Abs(p.X - 4)).First();
        Assert.True(at4.Y < 0, $"σy({at4.X}) = {at4.Y} MPa");
        // bảng cực trị: mọi tọa độ (trọng tâm phần tử) nằm trong mặt cắt x/40 + y/50 ≤ 1
        var tbl = j.GetProperty("tables")[0];
        foreach (var row in tbl.GetProperty("rows").EnumerateArray())
        {
            double x = row[1].GetDouble(), y = row[2].GetDouble();
            Assert.True(x > 0 && y > 0 && x / 40 + y / 50 < 1, $"({x}; {y})");
        }
    }
}
