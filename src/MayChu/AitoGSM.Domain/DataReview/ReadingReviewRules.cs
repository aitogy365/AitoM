namespace AitoGSM.Domain.DataReview;

/// <summary>
/// GD-5 (hồ sơ giao diện v3 – 3.2): «Xem xét từng số» – kỹ sư Chấp nhận / Loại / Ghi chú một lần đo.
/// Số đo gốc KHÔNG bị sửa hay xóa (C1): quyết định lưu riêng và chỉ áp lên chất lượng khi đọc.
/// Loại → «REJECTED»: không vào TB / nhỏ nhất / lớn nhất, không vẽ, mặc định không xuất (vẫn đếm là số hỏng).
/// Chấp nhận → số «nghi vấn» thành «hợp lệ». Ghi chú → chỉ lưu ghi chú.
/// </summary>
public static class ReadingReviewRules
{
    public const string Accepted = "ACCEPTED", Rejected = "REJECTED", Note = "NOTE";
    public static readonly string[] Decisions = [Accepted, Rejected, Note];
    public const int MaxNote = 1000;

    /// <summary>Lỗi nhập (null = hợp lệ).</summary>
    public static string? Validate(string decision, string? note)
    {
        if (!Decisions.Contains(decision)) return "Quyết định: ACCEPTED, REJECTED hoặc NOTE.";
        if (note is { Length: > MaxNote }) return $"Ghi chú tối đa {MaxNote} ký tự.";
        if (decision == Rejected && string.IsNullOrWhiteSpace(note)) return "Loại số đo phải ghi lý do.";
        if (decision == Note && string.IsNullOrWhiteSpace(note)) return "Ghi chú không được để trống.";
        return null;
    }

    /// <summary>Chất lượng sau xem xét.</summary>
    public static string Apply(string quality, string? decision) => decision switch
    {
        Rejected => "REJECTED",
        Accepted when quality == "SUSPECT" => "VALID",
        _ => quality,
    };

    public static bool CountsInStatistics(string? quality) => quality is not ("INVALID" or "REJECTED");
}
