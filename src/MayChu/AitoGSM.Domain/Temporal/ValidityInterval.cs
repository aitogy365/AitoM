namespace AitoMonitoring.Domain.Temporal;

/// <summary>
/// Khoảng hiệu lực nửa mở [From, To) theo UTC; To = null nghĩa là còn hiệu lực
/// (DMD-R01 §15.2 [QA-06]; ICD-01 §4).
/// </summary>
public readonly record struct ValidityInterval
{
    public DateTimeOffset From { get; }
    public DateTimeOffset? To { get; }

    public ValidityInterval(DateTimeOffset from, DateTimeOffset? to)
    {
        if (to is not null && to <= from)
            throw new ArgumentException("Thời điểm kết thúc hiệu lực phải sau thời điểm bắt đầu.", nameof(to));
        From = from.ToUniversalTime();
        To = to?.ToUniversalTime();
    }

    /// <summary>Thời điểm t thuộc [From, To).</summary>
    public bool Contains(DateTimeOffset t) => t >= From && (To is null || t < To);

    /// <summary>Hai khoảng nửa mở chồng lấn (khoảng liền kề [a,b) và [b,c) KHÔNG chồng lấn).</summary>
    public bool Overlaps(ValidityInterval other) =>
        (other.To is null || From < other.To) && (To is null || other.From < To);
}
