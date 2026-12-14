using AitoMonitoring.Contracts.Ingestion;
using AitoMonitoring.Domain.Ingestion;
using AitoMonitoring.Domain.Temporal;

namespace AitoMonitoring.UnitTests.Ingestion;

/// <summary>Bộ quyết định tiếp nhận – ICD-04 §2–4. Toàn bộ ID và số đo là HƯ CẤU.</summary>
public class IngestionEvaluatorTests
{
    private static readonly Guid Identity = Guid.Parse("8cbe4204-a07e-4937-abd9-9fcfcb025728");
    private static readonly Guid Project = Guid.Parse("12b134c5-97ea-444e-b6be-bd64ab18a50a");
    private static readonly Guid OtherProject = Guid.NewGuid();
    private static readonly Guid Source = Guid.Parse("aa9a37fb-f115-4ac2-aea5-b66fa99b8898");
    private static readonly Guid MeasA = Guid.Parse("651dd273-aaba-4fda-b743-29a8034e3a53");
    private static readonly Guid MeasB = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 11, 23, 7, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Switch = new(2026, 6, 15, 0, 0, 0, TimeSpan.Zero);

    private static CanonicalReading R(string id, DateTimeOffset at, Guid? meas = null, Guid? source = null, double v = 1824.6) =>
        new(id, source ?? Source, meas ?? MeasA, at, new RawValue(RawValue.KindNumber, v), "Hz", SourceTimestampQualities.SourceClock);

    private static CanonicalReadingBatch Batch(params CanonicalReading[] rs) =>
        new("1.0.0", Guid.NewGuid(), Identity, Project, Now, rs);

    private static IngestionLookup Lookup(IReadOnlyDictionary<SampleIdentity, string>? existing = null, Guid? sourceProject = null) => new(
        new Dictionary<Guid, RegisteredSignalSource> { [Source] = new(Source, Identity, sourceProject ?? Project) },
        [
            // Mapping hiệu lực: trước 15/06 → MeasA; từ 15/06 → MeasB (TC-07 đổi kênh/ánh xạ).
            new MappingVersion(Source, MeasA, new ValidityInterval(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), Switch), 1),
            new MappingVersion(Source, MeasB, new ValidityInterval(Switch, null), 2),
        ],
        existing ?? new Dictionary<SampleIdentity, string>(),
        new Dictionary<string, string>(StringComparer.Ordinal) { ["Hz"] = "frequency", ["kPa"] = "pressure" },
        new Dictionary<Guid, string> { [MeasA] = "frequency", [MeasB] = "frequency" });

    private static IReadOnlyList<ReadingOutcome> Eval(CanonicalReadingBatch b, IngestionLookup l, params string[] hashes) =>
        IngestionEvaluator.Evaluate(b, b.Readings.Select((r, i) => new HashedReading(r, hashes.Length > i ? hashes[i] : $"h{i}")).ToList(),
            l, Now, IngestionPolicy.Default);

    [Fact] // ICD04-T01 (mức đơn vị)
    public void MauHopLe_CoAnhXa_DuocNhan()
    {
        var o = Eval(Batch(R("s1", new(2026, 3, 1, 0, 0, 0, TimeSpan.Zero))), Lookup()).Single();
        Assert.Equal(ReadingStatuses.Accepted, o.Status);
        Assert.Equal(1, o.MappingRevision);
        Assert.True(o.CreatesLedgerEntry);
    }

    [Fact] // ICD04-T04
    public void HaiMauCungThoiDiemKhacId_GiuCaHai()
    {
        var at = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var o = Eval(Batch(R("s1", at), R("s2", at)), Lookup(), "h1", "h2");
        Assert.All(o, x => Assert.Equal(ReadingStatuses.Accepted, x.Status));
    }

    [Fact] // ICD04-T02, ICD02-T05
    public void GuiLaiCungNoiDung_LaTrungLap_KhongGhiSo()
    {
        var at = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var existing = new Dictionary<SampleIdentity, string> { [new(Identity, "s1", Source, MeasA)] = "h-cu" };
        var o = Eval(Batch(R("s1", at)), Lookup(existing), "h-cu").Single();
        Assert.Equal(ReadingStatuses.Duplicate, o.Status);
        Assert.False(o.CreatesLedgerEntry);
    }

    [Fact] // ICD02-T12, ICD04-T03 (mức mẫu)
    public void CungDanhTinhKhacNoiDung_LaXungDot_KhongGhiDe()
    {
        var at = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var existing = new Dictionary<SampleIdentity, string> { [new(Identity, "s1", Source, MeasA)] = "h-cu" };
        var o = Eval(Batch(R("s1", at)), Lookup(existing), "h-moi").Single();
        Assert.Equal(ReadingStatuses.Conflict, o.Status);
        Assert.Equal(IngestionErrorCodes.SampleIdCollision, o.Code);
        Assert.False(o.CreatesLedgerEntry);
    }

    [Fact]
    public void LapTrongCungLo_PhatHienTrungVaXungDot()
    {
        var at = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var o = Eval(Batch(R("s1", at), R("s1", at), R("s1", at, v: 2)), Lookup(), "h1", "h1", "h2");
        Assert.Equal([ReadingStatuses.Accepted, ReadingStatuses.Duplicate, ReadingStatuses.Conflict], o.Select(x => x.Status));
    }

    [Fact] // ICD04-T08: chọn mapping theo measuredAt, không theo thời điểm gửi
    public void AnhXaTheoThoiDiemDo_KhongTheoThoiDiemGui()
    {
        var truoc = Eval(Batch(R("s1", Switch.AddDays(-1), MeasA)), Lookup()).Single();
        var sau = Eval(Batch(R("s2", Switch.AddDays(1), MeasB)), Lookup()).Single();
        Assert.Equal((ReadingStatuses.Accepted, 1), (truoc.Status, truoc.MappingRevision!.Value));
        Assert.Equal((ReadingStatuses.Accepted, 2), (sau.Status, sau.MappingRevision!.Value));
    }

    [Fact] // GAP-01: measurementId nguồn gửi khác ánh xạ máy chủ → cách ly, không tin client
    public void MeasurementIdKhongKhopAnhXa_BiCachLy()
    {
        var o = Eval(Batch(R("s1", Switch.AddDays(1), MeasA)), Lookup()).Single();
        Assert.Equal(ReadingStatuses.Quarantined, o.Status);
        Assert.Equal(IngestionErrorCodes.SourceNotMapped, o.Code);
        Assert.Equal(MeasB, o.MappedMeasurementId);
        Assert.True(o.CreatesLedgerEntry); // giữ bằng chứng bền, không bỏ
    }

    [Fact]
    public void KhongCoAnhXaTaiThoiDiemDo_BiCachLy() =>
        Assert.Equal(ReadingStatuses.Quarantined,
            Eval(Batch(R("s1", new(2025, 12, 31, 0, 0, 0, TimeSpan.Zero))), Lookup()).Single().Status);

    [Fact] // ICD04-T13, ICD03-T11: nguồn của dự án khác / không đăng ký
    public void NguonKhongThuocDanhTinhHoacDuAn_BiTuChoi()
    {
        var at = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal(IngestionErrorCodes.SourceAuthFailed, Eval(Batch(R("s1", at, source: Guid.NewGuid())), Lookup()).Single().Code);
        Assert.Equal(IngestionErrorCodes.SourceAuthFailed, Eval(Batch(R("s1", at)), Lookup(sourceProject: OtherProject)).Single().Code);
    }

    [Fact]
    public void ThoiDiemDoOTuongLaiQuaDungSai_BiTuChoi()
    {
        var o = Eval(Batch(R("s1", Now.AddMinutes(6), MeasB)), Lookup()).Single();
        Assert.Equal(IngestionErrorCodes.ClockUnreliable, o.Code);
        Assert.Equal(ReadingStatuses.Accepted, Eval(Batch(R("s2", Now.AddMinutes(4), MeasB)), Lookup()).Single().Status);
    }

    [Theory]
    [InlineData(new[] { ReadingStatuses.Accepted, ReadingStatuses.Duplicate }, BatchStatuses.DurableAccepted)]
    [InlineData(new[] { ReadingStatuses.Accepted, ReadingStatuses.Rejected }, BatchStatuses.PartialAccepted)]
    [InlineData(new[] { ReadingStatuses.Quarantined }, BatchStatuses.PartialAccepted)]
    [InlineData(new[] { ReadingStatuses.Rejected, ReadingStatuses.Rejected }, BatchStatuses.Rejected)]
    public void TongHopTrangThaiLo(string[] statuses, string expected)
    {
        var outcomes = statuses.Select(s => new ReadingOutcome(R("x", Now), default, "h", s, null, null, null)).ToList();
        Assert.Equal(expected, IngestionEvaluator.Summarize(outcomes).Status);
    }

    private static CanonicalReading RU(string id, string unit, Guid? channel = null) =>
        R("u-" + id, new(2026, 3, 1, 0, 0, 0, TimeSpan.Zero)) with { SourceUnit = unit, ChannelId = channel };

    [Fact] // ICD04-T07: đơn vị không rõ → cách ly, không giả chuyển đổi
    public void DonViKhongCoTrongDanhMuc_BiCachLy() =>
        Assert.Equal(IngestionErrorCodes.UnitNotRegistered, Eval(Batch(RU("1", "Hertz")), Lookup()).Single().Code);

    [Fact] // SANFR §20: phân biệt hoa/thường (m ≠ M, hz ≠ Hz)
    public void DonViSaiHoaThuong_BiCachLy() =>
        Assert.Equal(IngestionErrorCodes.UnitNotRegistered, Eval(Batch(RU("2", "hz")), Lookup()).Single().Code);

    [Fact] // ICD01-T11 / ICD05-T08: khác thứ nguyên
    public void DonViKhacThuNguyen_BiCachLy()
    {
        var o = Eval(Batch(RU("3", "kPa")), Lookup()).Single();
        Assert.Equal((ReadingStatuses.Quarantined, IngestionErrorCodes.UnitDimensionMismatch), (o.Status, o.Code));
    }

    [Fact] // ICD-01 §3: kênh client tự khai không khớp ánh xạ
    public void KenhKhaiBaoKhongKhopAnhXa_BiCachLy() =>
        Assert.Equal(IngestionErrorCodes.SourceNotMapped, Eval(Batch(RU("4", "Hz", Guid.NewGuid())), Lookup()).Single().Code);
}
