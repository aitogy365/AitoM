using AitoGSM.Api.Access;
using AitoGSM.Domain.CongKhai;
using AitoGSM.Infrastructure.CongKhai;

namespace AitoGSM.Api.CongKhai;

/// <summary>
/// WEB-05 (AITOGY-GSM-WEB-R01): tiếp nhận khách liên hệ từ trang công khai /lien-he – POST công khai, KHÔNG cần đăng nhập.
/// multipart/form-data: ho_ten*, so_dien_thoai*, email, don_vi, nhu_cau (trinh-dien | bao-gia | thiet-bi | khac), cong_trinh, thoi_gian_mong_muon,
/// loi_nhan, dong_y* (bắt buộc tick), tep (.xlsx .pdf .png .jpg ≤ 5 MB – nhận dạng theo NỘI DUNG), utm_source/medium/campaign/content, trang_nguon.
/// Chống lạm dụng: giới hạn tần suất theo IP (RateLimit:LeadPerHour, mặc định 5/giờ), trường bẫy «website» (honeypot), kiểm tra độ dài.
/// Không dùng CAPTCHA bên thứ ba. Biểu mẫu HTML không JS (Accept: text/html) → 303 về /lien-he/?gui=ok|loi.
/// </summary>
public static class LeadEndpoints
{
    public const string Route = "/api/v1/cong-khai/lien-he";

    public static void MapLeadEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(Route, Receive).AllowAnonymous().DisableAntiforgery().RequireRateLimiting(RateLimits.Lead);
    }

    private static bool LaTrinhDuyetKhongJs(HttpContext http) =>
        http.Request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase);

    private static async Task<IResult> Receive(HttpContext http, LeadService svc, CancellationToken ct)
    {
        var html = LaTrinhDuyetKhongJs(http);
        IResult Loi(int status, string code, string detail, IEnumerable<string>? v = null) =>
            html ? SeeOther("/lien-he/?gui=loi") : ApiProblem.Of(http, status, code, detail, v);
        IResult Ok() => html ? SeeOther("/lien-he/?gui=ok") : Results.Json(new { ok = true }, statusCode: StatusCodes.Status201Created);

        if (!http.Request.HasFormContentType) return Loi(400, "KHONG_HOP_LE", "Cần gửi dạng biểu mẫu (multipart/form-data).");
        IFormCollection form;
        try { form = await http.Request.ReadFormAsync(ct); }
        catch (InvalidDataException) { return Loi(413, "TEP_QUA_CO", "Tệp đính kèm tối đa 5 MB."); }
        string? F(string k) => form.TryGetValue(k, out var v) ? v.ToString() : null;

        // Trường bẫy: người dùng thật không thấy ô này. Máy dò điền vào → trả như thành công, KHÔNG lưu.
        if (!string.IsNullOrEmpty(F("website"))) return Ok();

        var d = new KhachLienHe.DuLieu(F("ho_ten"), F("so_dien_thoai"), F("email"), F("don_vi"), F("nhu_cau"), F("cong_trinh"),
            F("thoi_gian_mong_muon"), F("loi_nhan"), F("dong_y") is "1" or "on" or "true");
        var loi = KhachLienHe.KiemTra(d);
        if (loi.Count > 0) return Loi(400, "KHONG_HOP_LE", "Biểu mẫu chưa hợp lệ.", loi.Select(l => $"{l.Truong}: {l.ThongDiep}"));

        LeadService.TepVao? tep = null;
        if (form.Files.GetFile("tep") is { Length: > 0 } file)
        {
            if (file.Length > KhachLienHe.TepToiDa) return Loi(413, "TEP_QUA_CO", "Tệp đính kèm tối đa 5 MB.");
            using var ms = new MemoryStream((int)file.Length);
            await file.CopyToAsync(ms, ct);
            var bytes = ms.ToArray();
            var loai = KhachLienHe.LoaiTep(bytes);
            if (loai is null) return Loi(400, "TEP_SAI_DINH_DANG", "Chỉ nhận tệp Excel (.xlsx), PDF hoặc ảnh (.png, .jpg).");
            tep = new(bytes, file.FileName, loai);
        }

        await svc.TiepNhanAsync(d, tep, (F("utm_source"), F("utm_medium"), F("utm_campaign"), F("utm_content")), F("trang_nguon"), http.TraceIdentifier, ct);
        return Ok();
    }

    private static IResult SeeOther(string url) => new SeeOtherResult(url);

    private sealed class SeeOtherResult(string url) : IResult
    {
        public Task ExecuteAsync(HttpContext http)
        {
            http.Response.StatusCode = StatusCodes.Status303SeeOther;
            http.Response.Headers.Location = url;
            return Task.CompletedTask;
        }
    }
}
