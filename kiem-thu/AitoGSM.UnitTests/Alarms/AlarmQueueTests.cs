using AitoGSM.Domain.Alarms;

namespace AitoGSM.UnitTests.Alarms;

/// <summary>
/// QM-02 (quy mô 1000 cảm biến, 21/12/2026): tính lại (RECALC) không được làm trễ cảnh báo số đo mới.
/// Trước đây bộ đánh giá đọc kết quả kỹ thuật theo computed_at, LIMIT 5000 TOÀN CỤC → hàng triệu dòng tính lại của một cảm biến
/// làm số đo mới của mọi cảm biến khác xếp hàng sau; nhóm cùng computed_at lớn hơn lô (một lần tính lại ghi cùng một computed_at)
/// thì phần vượt lô bị bỏ qua. Ở đây mô phỏng đúng câu truy vấn ClickHouse (bộ lọc con trỏ, LIMIT … BY phép đo, xếp vòng tròn)
/// trên bộ nhớ và kiểm chính sách trong <see cref="AlarmQueue"/>.
/// </summary>
public sealed class AlarmQueueTests
{
    private static readonly DateTime Now = new(2026, 12, 21, 3, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Stale = DataFreshness.MaxAge(300); // 15 phút

    private sealed record R(Guid Mid, string Key, DateTime MeasuredAt, DateTime Ts);

    /// <summary>Kho giả lập engineering_result + trạng thái mỗi phép đo (mốc computed_at + con trỏ measured_at trong nhóm mốc).</summary>
    private sealed class Store
    {
        public readonly List<R> Rows = [];
        public readonly Dictionary<Guid, (DateTime W, QueueCursor? C, DateTime? LastLive)> State = [];
        public readonly Dictionary<string, int> Evaluated = [];          // khóa → số lần đánh giá (phải = 1)
        public readonly List<(int Round, string Key)> Order = [];
        /// <summary>Điều kiện lọc thô chung của câu truy vấn: computed_at so với mốc NHỎ NHẤT của nhóm (lỗi CI 21/12: dùng «&gt;» loại mất nhóm cùng mốc đang có con trỏ).</summary>
        private DateTime MinW => State.Values.Min(s => s.W);

        /// <summary>Luồng SỐ ĐO MỚI (ưu tiên): mirror câu Live của AlarmService.</summary>
        public List<R> Live(DateTime upTo) => Rows
            .Where(r => r.Ts <= upTo && AlarmQueue.InPrefilter(r.Ts, MinW) && AlarmQueue.After(r.Ts, r.MeasuredAt, State[r.Mid].W, AlarmQueue.CursorFor(State[r.Mid].W, State[r.Mid].C)?.MeasuredAt)
                        && r.MeasuredAt > AlarmQueue.LiveAfter(State[r.Mid].LastLive, Now, Stale))
            .OrderBy(r => r.MeasuredAt).GroupBy(r => r.Mid).SelectMany(g => g.Take(AlarmQueue.LivePerMeasurement)).Take(AlarmQueue.LiveTotal).ToList();

        /// <summary>Luồng hàng đợi (mọi số đo sau con trỏ, gồm tính lại lịch sử): LIMIT K BY phép đo rồi xếp vòng tròn theo thứ hạng trong phép đo.</summary>
        public List<R> Backlog(DateTime upTo) => Rows
            .Where(r => r.Ts <= upTo && AlarmQueue.InPrefilter(r.Ts, MinW) && AlarmQueue.After(r.Ts, r.MeasuredAt, State[r.Mid].W, AlarmQueue.CursorFor(State[r.Mid].W, State[r.Mid].C)?.MeasuredAt))
            .GroupBy(r => r.Mid)
            .SelectMany(g => g.OrderBy(r => r.Ts).ThenBy(r => r.MeasuredAt).Take(AlarmQueue.BacklogPerMeasurement).Select((r, i) => (r, rn: i + 1)))
            .OrderBy(x => x.rn).ThenBy(x => x.r.Ts).Take(AlarmQueue.BacklogTotal).Select(x => x.r).ToList();

        private void Process(int round, IEnumerable<R> rows, bool live)
        {
            foreach (var r in rows.OrderBy(r => r.MeasuredAt))
            {
                if (Evaluated.ContainsKey(r.Key)) continue; // kiểm trùng theo lô (khóa đã có phiên đánh giá)
                Evaluated[r.Key] = 1;
                Order.Add((round, r.Key));
                var s = State[r.Mid];
                var isLive = AlarmQueue.IsLive(r.MeasuredAt, s.LastLive, Now, Stale);
                if (isLive) State[r.Mid] = s with { LastLive = r.MeasuredAt };
                else Assert.False(live && r.MeasuredAt > (s.LastLive ?? DateTime.MinValue), "luồng mới chỉ chứa số đo mới (trừ số đo về đúng mép hạn độ mới)");
            }
        }

        public void Round(int round)
        {
            var upTo = Now;
            // Giai đoạn 1 – số đo mới: KHÔNG dời mốc
            foreach (var g in Live(upTo).GroupBy(r => r.Mid)) Process(round, g, live: true);
            // Giai đoạn 2 – hàng đợi: dời mốc + con trỏ
            var rows = Backlog(upTo);
            var counts = rows.GroupBy(r => r.Mid).ToDictionary(g => g.Key, g => g.Count());
            var max = counts.Count == 0 ? 0 : counts.Values.Max();
            foreach (var g in rows.GroupBy(r => r.Mid))
            {
                var cut = AlarmQueue.Truncated(counts[g.Key], max, rows.Count, AlarmQueue.BacklogPerMeasurement, AlarmQueue.BacklogTotal);
                var plan = AlarmQueue.PlanBacklog(g.ToList(), r => r.Ts, r => r.MeasuredAt, cut);
                Process(round, plan.Process, live: false);
                if (plan.Next is { } n) State[g.Key] = State[g.Key] with { W = n.Ts, C = n };
            }
        }
    }

    [Fact]
    public void TinhLaiHangNghinDongCu_SoDoMoiVuotNguongCamBienKhac_DanhGiaNgayLuotDau()
    {
        var s = new Store();
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var w0 = Now.AddMinutes(-10);
        s.State[a] = (w0, null, Now.AddMinutes(-5));
        s.State[b] = (w0, null, Now.AddMinutes(-5));
        // Tính lại 30 000 kết quả cũ của A (một lần tính → CÙNG computed_at), ghi TRƯỚC số đo mới của B
        var recalcAt = Now.AddMinutes(-2);
        for (var i = 0; i < 30_000; i++) s.Rows.Add(new R(a, $"A{i}", Now.AddDays(-400).AddMinutes(i), recalcAt));
        // Số đo mới của B (vượt ngưỡng) ghi SAU
        s.Rows.Add(new R(b, "B-new", Now.AddMinutes(-1), Now.AddMinutes(-1)));

        s.Round(1);
        Assert.Contains((1, "B-new"), s.Order);
        Assert.Equal(Now.AddMinutes(-1), s.State[b].LastLive);
        // Một lượt không xử lý hết lịch sử của A – có hạn mức mỗi lượt
        Assert.True(s.Evaluated.Count <= AlarmQueue.BacklogPerMeasurement + 1);
    }

    [Fact]
    public void TinhLaiLichSu_KhongChanSoDoMoiCuaChinhCamBienDo()
    {
        var s = new Store();
        Guid a = Guid.NewGuid();
        s.State[a] = (Now.AddMinutes(-10), null, Now.AddMinutes(-5));
        for (var i = 0; i < 12_000; i++) s.Rows.Add(new R(a, $"A{i}", Now.AddDays(-30).AddMinutes(i), Now.AddMinutes(-3)));
        s.Rows.Add(new R(a, "A-new", Now.AddMinutes(-1), Now.AddMinutes(-1)));
        s.Round(1);
        Assert.Contains((1, "A-new"), s.Order);
        Assert.Equal(Now.AddMinutes(-1), s.State[a].LastLive);
    }

    [Fact]
    public void NhieuLuot_DiHetKhongSotKhongTrung_KeCaNhomCungComputedAtLonHonLo()
    {
        var s = new Store();
        var mids = Enumerable.Range(0, 8).Select(_ => Guid.NewGuid()).ToList();
        foreach (var m in mids) s.State[m] = (Now.AddHours(-1), null, Now.AddMinutes(-30));
        var rnd = new Random(7);
        var n = 0;
        // Cảm biến 0: 23 456 dòng cùng một computed_at (lớn hơn lô 5000) → trước đây phần vượt lô bị bỏ qua
        for (var i = 0; i < 23_456; i++) s.Rows.Add(new R(mids[0], $"k{n++}", Now.AddDays(-100).AddSeconds(i * 37), Now.AddMinutes(-20)));
        // Các cảm biến khác: lẫn nhiều lần tính, computed_at trùng, measured_at trùng giữa các lần tính
        foreach (var m in mids.Skip(1))
            for (var run = 0; run < 5; run++)
            {
                var ts = Now.AddMinutes(-19 + rnd.Next(0, 3));
                for (var i = 0; i < rnd.Next(100, 4_000); i++) s.Rows.Add(new R(m, $"k{n++}", Now.AddDays(-50).AddMinutes(i), ts));
            }
        var rounds = 0;
        while (s.Evaluated.Count < s.Rows.Count && rounds < 200) s.Round(++rounds);
        Assert.Equal(s.Rows.Count, s.Evaluated.Count);          // không sót
        Assert.All(s.Evaluated.Values, v => Assert.Equal(1, v));  // không trùng
        Assert.True(rounds <= 15, $"{rounds} lượt");
        var before = s.Evaluated.Count;
        s.Round(++rounds);
        Assert.Equal(before, s.Evaluated.Count);
        Assert.Empty(s.Backlog(Now));                             // mốc + con trỏ đã qua mọi dòng
    }

    [Theory]
    [InlineData(-1, true)]      // mới hơn số đo trực tiếp cuối, còn trong hạn độ mới
    [InlineData(-6, false)]     // cũ hơn số đo trực tiếp cuối (tính lại / gửi bù)
    public void LiveAfter_KhopVoiIsLive(int minutes, bool live)
    {
        var last = Now.AddMinutes(-5);
        var t = Now.AddMinutes(minutes);
        Assert.Equal(live, AlarmQueue.IsLive(t, last, Now, Stale));
        Assert.Equal(live, t > AlarmQueue.LiveAfter(last, Now, Stale));
    }

    [Fact]
    public void LiveAfter_SoDoQuaHanDoMoi_KhongVaoLuongMoi()
    {
        var t = Now - Stale - TimeSpan.FromSeconds(1);
        Assert.False(AlarmQueue.IsLive(t, null, Now, Stale));
        Assert.False(t > AlarmQueue.LiveAfter(null, Now, Stale));
        var edge = Now - Stale; // đúng hạn: vẫn mới (như DataFreshness)
        Assert.True(AlarmQueue.IsLive(edge, null, Now, Stale));
        Assert.True(edge > AlarmQueue.LiveAfter(null, Now, Stale));
    }

    [Fact]
    public void PlanBacklog_LoKhongDay_ConTroQuaHetNhom()
    {
        var m = Guid.NewGuid();
        var ts = Now.AddMinutes(-1);
        var rows = new[] { new R(m, "1", Now.AddDays(-2), ts), new R(m, "2", Now.AddDays(-1), ts) };
        var p = AlarmQueue.PlanBacklog(rows, r => r.Ts, r => r.MeasuredAt, truncated: false);
        Assert.Equal(2, p.Process.Count);
        Assert.Equal(new QueueCursor(ts, null), p.Next);
    }

    [Fact]
    public void PlanBacklog_LoDay_BoNhomCuoi_ConTroTrongNhom()
    {
        var m = Guid.NewGuid();
        var ts = Now.AddMinutes(-1);
        var rows = new[] { new R(m, "1", Now.AddDays(-3), ts), new R(m, "2", Now.AddDays(-2), ts), new R(m, "3", Now.AddDays(-2), ts) };
        var p = AlarmQueue.PlanBacklog(rows, r => r.Ts, r => r.MeasuredAt, truncated: true);
        Assert.Equal(["1"], p.Process.Select(r => r.Key));
        Assert.Equal(new QueueCursor(ts, Now.AddDays(-3)), p.Next);
    }

    [Fact]
    public void CursorFor_ChiDungKhiCungMoc()
    {
        var w = Now.AddMinutes(-1);
        Assert.Null(AlarmQueue.CursorFor(w, null));
        Assert.Null(AlarmQueue.CursorFor(w, new QueueCursor(w.AddMilliseconds(-1), Now)));
        Assert.Equal(Now, AlarmQueue.CursorFor(w, new QueueCursor(w, Now))?.MeasuredAt);
        Assert.Null(AlarmQueue.CursorFor(w, new QueueCursor(w, null))); // cả nhóm mốc đã xong
    }

    [Theory]
    [InlineData(5000, 5000, 6000, true)]    // chạm hạn mức một phép đo
    [InlineData(10, 30, 20000, false)]       // tổng chạm hạn mức nhưng phép đo đã hết hàng (thứ hạng 11..29 đã lấy đủ ở phép đo khác)
    [InlineData(29, 30, 20000, true)]        // có thể bị cắt ở thứ hạng 30
    [InlineData(30, 30, 20000, true)]
    [InlineData(10, 30, 15000, false)]
    public void Truncated_TheoThuHangVongTron(int count, int max, int total, bool cut) =>
        Assert.Equal(cut, AlarmQueue.Truncated(count, max, total, AlarmQueue.BacklogPerMeasurement, AlarmQueue.BacklogTotal));
}
