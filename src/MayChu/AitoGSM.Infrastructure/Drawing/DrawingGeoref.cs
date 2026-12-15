namespace AitoGSM.Infrastructure.Drawing;

using AitoGSM.Infrastructure.Persistence;

/// <summary>Nắn ảnh 2 điểm: điểm ảnh (px, py – gốc trên trái) → tọa độ mét (x, y).</summary>
public sealed record Georef(double Px1, double Py1, double X1, double Y1, double Px2, double Py2, double X2, double Y2);

/// <summary>Toán nắn ảnh nền 2 điểm (phép đồng dạng) + đọc kích thước ảnh – giai đoạn D Đồ họa (15/12/2026).</summary>
public static class DrawingGeoref
{
    /// <summary>Ảnh: 4 góc (0,0)…(w,h) qua phép đồng dạng 2 điểm → khung bao mét.</summary>
    public static void SetBbox(DrawingSheet d, Georef g, double w, double h)
    {
        var xs = new List<double>(); var ys = new List<double>();
        foreach (var (px, py) in new[] { (0.0, 0.0), (w, 0.0), (0.0, h), (w, h) }) { var (x, y) = Apply(g, px, py); xs.Add(x); ys.Add(y); }
        d.MinX = xs.Min(); d.MaxX = xs.Max(); d.MinY = ys.Min(); d.MaxY = ys.Max();
    }

    /// <summary>Phép đồng dạng (xoay + tỷ lệ + tịnh tiến) từ 2 cặp điểm; trục ảnh hướng xuống → lật Y trước khi khớp.</summary>
    public static (double X, double Y) Apply(Georef g, double px, double py)
    {
        // số phức: w = a·z + b, z = (px, −py)
        double z1r = g.Px1, z1i = -g.Py1, z2r = g.Px2, z2i = -g.Py2;
        double dzr = z2r - z1r, dzi = z2i - z1i, dwr = g.X2 - g.X1, dwi = g.Y2 - g.Y1;
        var den = dzr * dzr + dzi * dzi;
        double ar = (dwr * dzr + dwi * dzi) / den, ai = (dwi * dzr - dwr * dzi) / den;
        double br = g.X1 - (ar * z1r - ai * z1i), bi = g.Y1 - (ar * z1i + ai * z1r);
        double zr = px, zi = -py;
        return (ar * zr - ai * zi + br, ar * zi + ai * zr + bi);
    }

    /// <summary>Đọc kích thước PNG / JPEG từ đầu tệp (không cần thư viện ảnh).</summary>
    public static (double W, double H)? ReadImageSize(byte[] b)
    {
        if (b.Length > 24 && b[0] == 0x89 && b[1] == 0x50) return ((b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19], (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23]);
        if (b.Length > 4 && b[0] == 0xFF && b[1] == 0xD8)
        {
            var i = 2;
            while (i + 9 < b.Length)
            {
                if (b[i] != 0xFF) { i++; continue; }
                var m = b[i + 1]; var len = (b[i + 2] << 8) | b[i + 3];
                if (m is >= 0xC0 and <= 0xCF && m is not (0xC4 or 0xC8 or 0xCC)) return ((b[i + 7] << 8) | b[i + 8], (b[i + 5] << 8) | b[i + 6]);
                i += 2 + len;
            }
        }
        return null;
    }
}
