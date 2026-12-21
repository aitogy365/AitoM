using System.Text;

namespace AitoGSM.Infrastructure.Mail;

/// <summary>
/// WEB-06: các hàm thuần để đọc thư Gmail (tách khỏi dịch vụ gọi API để kiểm thử đơn vị được).
/// </summary>
public static class ThuDenPhanTich
{
    public const int BodyMax = 4000;
    public const int SubjectMax = 300;
    public const int NameMax = 200;
    public const int AddressMax = 320;

    /// <summary>Tách tên và địa chỉ từ tiêu đề From: "Tên &lt;a@b.c&gt;" hoặc "a@b.c".</summary>
    public static (string? Name, string Address) TachNguoiGui(string? header)
    {
        var s = (header ?? "").Trim();
        var lt = s.LastIndexOf('<');
        var gt = s.LastIndexOf('>');
        string addr, name = "";
        if (lt >= 0 && gt > lt)
        {
            addr = s[(lt + 1)..gt].Trim();
            name = s[..lt].Trim().Trim('"').Trim();
        }
        else addr = s;
        addr = Cat(addr, AddressMax) ?? "";
        return (string.IsNullOrWhiteSpace(name) ? null : Cat(name, NameMax), addr);
    }

    /// <summary>Cắt chuỗi theo độ dài tối đa, trả null nếu rỗng.</summary>
    public static string? Cat(string? s, int max)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim();
        return t.Length > max ? t[..max] : t;
    }

    /// <summary>Giải mã base64url (chuẩn của Gmail API) sang văn bản UTF-8.</summary>
    public static string? GiaiMaBase64Url(string? data)
    {
        if (string.IsNullOrEmpty(data)) return null;
        var b64 = data.Replace('-', '+').Replace('_', '/');
        switch (b64.Length % 4)
        {
            case 2: b64 += "=="; break;
            case 3: b64 += "="; break;
        }
        try { return Encoding.UTF8.GetString(Convert.FromBase64String(b64)); }
        catch (FormatException) { return null; }
    }
}
