using System.IO.Compression;
using System.Net;
using System.Text;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.CongKhai;

/// <summary>
/// WEB-05 (AITOGY-GSM-WEB-R01): API tiếp nhận khách liên hệ POST /api/v1/cong-khai/lien-he – công khai, không cần đăng nhập.
/// Hợp lệ / thiếu trường / quá tần suất / tệp sai định dạng / tệp quá cỡ / honeypot / thông báo lỗi không mất bản ghi / Telegram giả lập.
/// Dữ liệu HƯ CẤU; Telegram dùng token giả + bộ xử lý HTTP giả (không gọi api.telegram.org).
/// </summary>
public sealed class LeadApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IDisposable
{
    private const string Url = "/api/v1/cong-khai/lien-he";
    private readonly string _upload = Path.Combine(Path.GetTempPath(), "aito-lien-he-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_upload, true); } catch (IOException) { } }

    /// <summary>Bắt mọi yêu cầu gửi Telegram; trả mã cấu hình được.</summary>
    private sealed class TelegramGia(HttpStatusCode tra) : HttpMessageHandler
    {
        public List<(Uri Url, string Body)> Da { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Da.Add((r.RequestUri!, r.Content is null ? "" : await r.Content.ReadAsStringAsync(ct)));
            return new HttpResponseMessage(tra) { Content = new StringContent("{\"ok\":" + (tra == HttpStatusCode.OK ? "true" : "false") + "}") };
        }
    }

    private WebApplicationFactory<Program> Api(TelegramGia? tg = null, int perHour = 10000) =>
        new AitoApiFactory(fx.ConnectionString, new Dictionary<string, string>
        {
            ["RateLimit:LeadPerHour"] = perHour.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Web:LeadUploadDir"] = _upload,
            ["Web:TelegramBotToken"] = "000000:token-gia-lap-kiem-thu",
            ["Web:TelegramChatId"] = "-100000000",
        }).WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            if (tg is not null) s.AddHttpClient("web-telegram").ConfigurePrimaryHttpMessageHandler(() => tg);
        }));

    private static MultipartFormDataContent Form(string hoTen = "Khách hư cấu", string sdt = "0912 345 678", string nhuCau = "trinh-dien",
        bool dongY = true, string? honeypot = null, (byte[] Data, string Name)? tep = null, string utmContent = "VID-HU-CAU-01")
    {
        var f = new MultipartFormDataContent
        {
            { new StringContent(hoTen), "ho_ten" }, { new StringContent(sdt), "so_dien_thoai" }, { new StringContent("khach@hu-cau.test"), "email" },
            { new StringContent("Ban QLDA hư cấu"), "don_vi" }, { new StringContent(nhuCau), "nhu_cau" }, { new StringContent("dap-ho-chua"), "cong_trinh" },
            { new StringContent("Sáng thứ Hai"), "thoi_gian_mong_muon" }, { new StringContent("Lời nhắn hư cấu"), "loi_nhan" },
            { new StringContent("zalo"), "utm_source" }, { new StringContent("video"), "utm_medium" }, { new StringContent("aitogsm-r01"), "utm_campaign" },
            { new StringContent(utmContent), "utm_content" }, { new StringContent("/lien-he"), "trang_nguon" },
        };
        if (dongY) f.Add(new StringContent("1"), "dong_y");
        if (honeypot is not null) f.Add(new StringContent(honeypot), "website");
        if (tep is { } t) f.Add(new ByteArrayContent(t.Data), "tep", t.Name);
        return f;
    }

    private async Task<List<Lead>> LeadsCua(string hoTen)
    {
        await using var db = fx.CreateDb();
        return await db.Leads.AsNoTracking().Where(l => l.FullName == hoTen).ToListAsync();
    }

    private static byte[] Xlsx()
    {
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true)) { z.CreateEntry("[Content_Types].xml"); z.CreateEntry("xl/workbook.xml"); }
        return ms.ToArray();
    }

    [PostgresFact]
    public async Task HopLe_LuuBanGhi_KemUtm_GhiNhatKy_ThongBaoTelegram()
    {
        var tg = new TelegramGia(HttpStatusCode.OK);
        await using var f = Api(tg);
        var c = f.CreateClient();
        var ten = "Khách hợp lệ " + Guid.NewGuid().ToString("N")[..6];
        var r = await c.PostAsync(Url, Form(hoTen: ten));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);

        var l = Assert.Single(await LeadsCua(ten));
        Assert.Equal("0912 345 678", l.Phone);
        Assert.Equal("trinh-dien", l.Need);
        Assert.Equal("dap-ho-chua", l.Project);
        Assert.Equal(("zalo", "video", "aitogsm-r01", "VID-HU-CAU-01"), (l.UtmSource, l.UtmMedium, l.UtmCampaign, l.UtmContent));
        Assert.Equal("/lien-he", l.SourcePage);
        Assert.True(l.Consent);
        Assert.True(l.ReceivedAt > DateTimeOffset.UtcNow.AddMinutes(-5));
        Assert.Equal("SENT", l.TelegramStatus);

        await using var db = fx.CreateDb();
        Assert.True(await db.AuditEvents.AnyAsync(a => a.Action == "LEAD_RECEIVED" && a.TargetId == l.LeadId));

        var (url, body) = Assert.Single(tg.Da);
        Assert.Contains("/bot000000:token-gia-lap-kiem-thu/sendMessage", url.ToString());
        Assert.Contains("-100000000", body);
        Assert.Contains("Nhu cầu: Đặt lịch xem trình diễn", System.Text.Json.Nodes.JsonNode.Parse(body)!["text"]!.GetValue<string>());
        Assert.Contains("Mã video nguồn: VID-HU-CAU-01", System.Text.Json.Nodes.JsonNode.Parse(body)!["text"]!.GetValue<string>());
        Assert.Contains(ten, System.Text.Json.Nodes.JsonNode.Parse(body)!["text"]!.GetValue<string>());
    }

    [PostgresFact]
    public async Task ThongBaoThatBai_KhongMatBanGhi()
    {
        await using var f = Api(new TelegramGia(HttpStatusCode.InternalServerError));
        var ten = "Khách TB lỗi " + Guid.NewGuid().ToString("N")[..6];
        Assert.Equal(HttpStatusCode.Created, (await f.CreateClient().PostAsync(Url, Form(hoTen: ten))).StatusCode);
        var l = Assert.Single(await LeadsCua(ten));
        Assert.Equal("FAILED", l.TelegramStatus);
        Assert.Equal("NOT_CONFIGURED", l.EmailStatus); // kiểm thử không có Smtp:Host
        Assert.False(string.IsNullOrEmpty(l.NotifyError));
    }

    [PostgresFact]
    public async Task ThieuTruongBatBuoc_400_KhongLuu()
    {
        await using var f = Api();
        var c = f.CreateClient();
        var r = await c.PostAsync(Url, Form(hoTen: "", sdt: ""));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        var s = await r.Content.ReadAsStringAsync();
        Assert.Contains("ho_ten", s); Assert.Contains("so_dien_thoai", s);

        var ten = "Khách không đồng ý " + Guid.NewGuid().ToString("N")[..6];
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync(Url, Form(hoTen: ten, dongY: false))).StatusCode);
        Assert.Empty(await LeadsCua(ten));
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync(Url, Form(nhuCau: "khong-co"))).StatusCode);
    }

    [PostgresFact]
    public async Task QuaTanSuat_429()
    {
        await using var f = Api(perHour: 2);
        var c = f.CreateClient();
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++) codes.Add((await c.PostAsync(Url, Form(hoTen: $"Khách tần suất {i} {Guid.NewGuid():N}"))).StatusCode);
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Created, HttpStatusCode.TooManyRequests], codes);
    }

    [PostgresFact]
    public async Task TepSaiDinhDang_400_DuDatTenPdf()
    {
        await using var f = Api();
        var ten = "Khách tệp sai " + Guid.NewGuid().ToString("N")[..6];
        var r = await f.CreateClient().PostAsync(Url, Form(hoTen: ten, nhuCau: "thiet-bi", tep: (Encoding.ASCII.GetBytes("MZ day la tep chay"), "danh-sach.pdf")));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Contains("TEP_SAI_DINH_DANG", await r.Content.ReadAsStringAsync());
        Assert.Empty(await LeadsCua(ten));
    }

    [PostgresFact]
    public async Task TepQuaCo_413()
    {
        await using var f = Api();
        var big = new byte[5 * 1024 * 1024 + 1]; "%PDF-"u8.CopyTo(big);
        var ten = "Khách tệp lớn " + Guid.NewGuid().ToString("N")[..6];
        var r = await f.CreateClient().PostAsync(Url, Form(hoTen: ten, nhuCau: "bao-gia", tep: (big, "lon.pdf")));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, r.StatusCode);
        Assert.Contains("TEP_QUA_CO", await r.Content.ReadAsStringAsync());
        Assert.Empty(await LeadsCua(ten));
    }

    [PostgresFact]
    public async Task TepHopLe_LuuNgoaiWebRoot_TenTheoNoiDung()
    {
        await using var f = Api();
        var ten = "Khách có tệp " + Guid.NewGuid().ToString("N")[..6];
        var r = await f.CreateClient().PostAsync(Url, Form(hoTen: ten, nhuCau: "thiet-bi", tep: (Xlsx(), "../../thiet-bi.pdf")));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var l = Assert.Single(await LeadsCua(ten));
        Assert.Equal("xlsx", l.FileType);                  // theo nội dung, không theo tên ".pdf"
        Assert.Equal("../../thiet-bi.pdf", l.FileOriginalName); // tên gốc chỉ lưu làm thông tin
        var path = Path.Combine(_upload, l.FileStoredName!);
        Assert.True(File.Exists(path));
        Assert.StartsWith(Path.GetFullPath(_upload), Path.GetFullPath(path));
        Assert.EndsWith(".xlsx", path);
    }

    [PostgresFact]
    public async Task Honeypot_GiaThanhCong_KhongLuu()
    {
        await using var f = Api();
        var ten = "Máy dò " + Guid.NewGuid().ToString("N")[..6];
        Assert.Equal(HttpStatusCode.Created, (await f.CreateClient().PostAsync(Url, Form(hoTen: ten, honeypot: "http://spam.test"))).StatusCode);
        Assert.Empty(await LeadsCua(ten));
    }

    [PostgresFact]
    public async Task BieuMauHtmlKhongJs_ChuyenVeTrangLienHe()
    {
        await using var f = Api();
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var req = new HttpRequestMessage(HttpMethod.Post, Url) { Content = Form(hoTen: "Khách không JS " + Guid.NewGuid().ToString("N")[..6]) };
        req.Headers.Accept.ParseAdd("text/html");
        var r = await c.SendAsync(req);
        Assert.Equal(HttpStatusCode.SeeOther, r.StatusCode);
        Assert.Equal("/lien-he/?gui=ok", r.Headers.Location!.OriginalString);
    }
}
