using AitoGSM.Contracts.Devices;
using System.Text;
using System.Text.Json;
using AitoGSM.Domain.Gateway;
using AitoGSM.Infrastructure.Gateway;

namespace AitoGSM.UnitTests.Gateway;

/// <summary>
/// USR-M100 4G – máy chủ gửi lệnh ACE ADL-200A qua MQTT truyền trong suốt (QĐ chủ dự án 26/11/2026). Phản hồi ACE theo tài liệu
/// "ADL-200A Specifications, Commands / Protocol" (Documents/rfcode/ACE); cách M100 cắt gói theo sổ tay USR-M100 V1.0.1 §7.1.
/// </summary>
public sealed class UsrM100Tests
{
    private static readonly TimeZoneInfo Vn = TimeZoneInfo.CreateCustomTimeZone("UTC+7", TimeSpan.FromHours(7), "UTC+7", "UTC+7");

    [Fact] // đo đúng mốc tròn theo giờ dự án: 10:03:20 (+07) chu kỳ 5 phút → 10:05:00; đúng mốc → mốc sau; 1 ngày → 00:00 giờ địa phương
    public void MocKeTiep_TheoGioDuAn()
    {
        var t = new DateTime(2026, 11, 26, 3, 3, 20, DateTimeKind.Utc); // 10:03:20 +07
        Assert.Equal(new DateTime(2026, 11, 26, 3, 5, 0, DateTimeKind.Utc), UsrM100.NextMark(t, 300, Vn));
        Assert.Equal(new DateTime(2026, 11, 26, 3, 10, 0, DateTimeKind.Utc), UsrM100.NextMark(new DateTime(2026, 11, 26, 3, 5, 0, DateTimeKind.Utc), 300, Vn));
        Assert.Equal(new DateTime(2026, 11, 26, 17, 0, 0, DateTimeKind.Utc), UsrM100.NextMark(t, 86400, Vn)); // 00:00 ngày 27 (+07)
    }

    [Fact] // M100 gom gói theo khoảng nghỉ – một dòng có thể bị cắt, nhiều dòng dính liền; ghép lại đúng dòng MES
    public void GhepDong_ManhCatVaDinhLien()
    {
        var a = new UsrM100.LineAssembler();
        a.Add(Encoding.ASCII.GetBytes("<<!01,03,MES:01,1,26/11/26,10:05:02,00002"));
        a.Add(Encoding.ASCII.GetBytes("40000;\r\n<<!01,03,MES:01,5,26/11/26,10:05:02,0000003000;<<!01,03,MES:02,1,26/11/26,10:05:03,0000000000;"));
        var lines = a.Lines();
        Assert.Equal(3, lines.Count);
        var p = AceAdl200a.Parse(lines, 3);
        Assert.Equal(3, p.Readings.Count);
        Assert.Equal(2400.0, (double)p.Readings[0].Raw * 0.01, 6);
        Assert.False(a.HasNak);
        a.Add(Encoding.ASCII.GetBytes("<<!01,03,NAK:04;"));
        Assert.True(a.HasNak);
    }

    [Fact] // bản tin máy chủ dựng đúng schema gateway (kiểm bằng chính bộ đọc của máy chủ); cùng mốc → cùng messageId (chống trùng khi hỏi lại)
    public void BanTin_DungSchema_CungMocCungMessageId()
    {
        var mark = new DateTime(2026, 11, 26, 3, 5, 0, DateTimeKind.Utc);
        var lines = new[] { "<<!01,03,MES:01,1,26/11/26,10:05:02,0000240000;" };
        var e1 = UsrM100.Envelope("DA-01", "ST02", "M100A", mark, 300, "COM1", 3, "ADL-7", lines, 28_000, null);
        var (env, errors) = GatewayEnvelopeParser.Parse(JsonSerializer.SerializeToElement(e1));
        Assert.Empty(errors);
        Assert.Equal(("M100A", "USR-M100", "4G", "MQTT", "COM1", 3, "GOOD", 28_000), (env!.GatewayId, env.GatewayModel, env.NetworkType, env.TransportProtocol,
            env.Devices[0].Port, env.Devices[0].SlaveId, env.Devices[0].CommStatus, env.Devices[0].MeasureMs));
        Assert.Equal(new DateTimeOffset(mark), env.Timestamp);
        var e2 = UsrM100.Envelope("DA-01", "ST02", "M100A", mark, 300, "COM1", 3, "ADL-7", [], 5_000, "TIMEOUT");
        var (env2, err2) = GatewayEnvelopeParser.Parse(JsonSerializer.SerializeToElement(e2));
        Assert.Empty(err2);
        Assert.Equal(env.MessageId, env2!.MessageId);
        Assert.Equal(("ERROR", "TIMEOUT"), (env2.Devices[0].CommStatus, env2.Devices[0].ErrorCode));
        // mốc sau = số thứ tự kế tiếp (thiếu mốc → MISSING_SEQUENCE); cổng/logger khác = chuỗi riêng
        Assert.Equal(env.Sequence + 1, UsrM100.Sequence(mark.AddSeconds(300), 300));
        Assert.NotEqual(UsrM100.BootId(300, "COM1", 3), UsrM100.BootId(300, "COM2", 3));
    }

    /// <summary>
    /// RS-10: «Đo ngay» lúc 10:20 (chu kỳ 1 giờ, mốc 10:00 đã đo). Trước: sequence = unix_giây / chu kỳ (chia nguyên) → TRÙNG messageId với mốc 10:00,
    /// nội dung khác → máy chủ báo MESSAGE_ID_REUSED và bỏ số đo (không báo người dùng). Nay mỗi lần đo ngay là một chuỗi riêng (bootId riêng, sequence 1):
    /// không trùng mốc định kỳ, không tạo «thiếu số thứ tự» giả giữa hai lần đo ngay.
    /// </summary>
    [Fact]
    public void DoNgay_KhongTrungMessageIdVoiMocDinhKy()
    {
        var periodic = new DateTime(2026, 12, 22, 3, 0, 0, DateTimeKind.Utc);
        var now = periodic.AddMinutes(20);
        var lines = new[] { "<<!01,03,MES:01,1,22/12/26,10:20:02,0000240000;" };
        var (ePer, _) = GatewayEnvelopeParser.Parse(JsonSerializer.SerializeToElement(UsrM100.Envelope("DA-01", "ST02", "M100A", periodic, 3600, "COM1", 3, "ADL-7", lines, 28_000, null)));
        var (eNow, err) = GatewayEnvelopeParser.Parse(JsonSerializer.SerializeToElement(UsrM100.Envelope("DA-01", "ST02", "M100A", now, 3600, "COM1", 3, "ADL-7", lines, 28_000, null, manual: true)));
        Assert.Empty(err);
        Assert.NotEqual(ePer!.MessageId, eNow!.MessageId);
        Assert.NotEqual(ePer.BootId, eNow.BootId);
        Assert.Equal(1, eNow.Sequence);
        Assert.Equal(new DateTimeOffset(now), eNow.Timestamp);
        // hai lần đo ngay khác giây → hai chuỗi khác nhau; cùng giây (gửi lại) → cùng messageId (chống trùng)
        var (eNow2, _) = GatewayEnvelopeParser.Parse(JsonSerializer.SerializeToElement(UsrM100.Envelope("DA-01", "ST02", "M100A", now.AddSeconds(30), 3600, "COM1", 3, "ADL-7", lines, 28_000, null, manual: true)));
        Assert.NotEqual(eNow.MessageId, eNow2!.MessageId);
        var (eNowAgain, _) = GatewayEnvelopeParser.Parse(JsonSerializer.SerializeToElement(UsrM100.Envelope("DA-01", "ST02", "M100A", now, 3600, "COM1", 3, "ADL-7", [], 5_000, "TIMEOUT", manual: true)));
        Assert.Equal(eNow.MessageId, eNowAgain!.MessageId);
    }

    [Fact] // đồng bộ giờ: đọc GDD (yy/MM/dd hoặc yy,MM,dd) + GTT; lệnh SDD/STT đúng tài liệu ACE; ACK đúng logger
    public void DongHoLogger_DocVaLenhChinhGio()
    {
        Assert.Equal(new DateTime(2018, 11, 24, 18, 22, 23), UsrM100.DeviceClock(["<<!01,01,GDD:18/11/24;", "<<!01,01,GTT:18:22:23;"]));
        Assert.Equal(new DateTime(2018, 11, 24, 18, 27, 49), UsrM100.DeviceClock(["<<!01,01,GDD:18,11,24;", "<<!01,01,GTT:18,27,49;"]));
        Assert.Null(UsrM100.DeviceClock(["<<!01,01,NAK:04;"]));
        var t = new DateTime(2026, 11, 26, 9, 5, 7);
        Assert.Equal(">>?1,2,SDD:26,11,26;\r", UsrM100.SetDate(2, t));
        Assert.Equal(">>?1,2,STT:09,05,07;\r", UsrM100.SetTime(2, t));
        Assert.True(UsrM100.IsAck(["<<!01,02,ACK;"], 2));
        Assert.False(UsrM100.IsAck(["<<!01,03,ACK;"], 2));
    }

    [Fact] // quyền MQTT của M100: chỉ gửi up 2 cổng + will, chỉ nhận down 2 cổng – không có telemetry/config
    public void QuyenMqtt_ChiCacChuDeCuaM100()
    {
        var acls = GatewayService.M100Acls("aitomonitoring/v1/DA-01/ST02/M100A");
        var list = acls.Select(x => (x!["acltype"]!.GetValue<string>(), x["topic"]!.GetValue<string>())).ToList();
        Assert.Equal(7, list.Count);
        Assert.Contains(("publishClientSend", "aitomonitoring/v1/DA-01/ST02/M100A/com1/up"), list);
        Assert.Contains(("subscribeLiteral", "aitomonitoring/v1/DA-01/ST02/M100A/com2/down"), list);
        Assert.Contains(("publishClientSend", "aitomonitoring/v1/DA-01/ST02/M100A/will"), list);
        Assert.DoesNotContain(list, x => x.Item2.EndsWith("/telemetry", StringComparison.Ordinal) || x.Item2.EndsWith("/config", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ phiên trao đổi byte thô
    private static (M100Session S, List<string> Sent) Session(Func<string, string?> reply, int fragments = 2)
    {
        var sent = new List<string>();
        M100Session? s = null;
        s = new M100Session((topic, data, ct) =>
        {
            var cmd = Encoding.ASCII.GetString(data);
            lock (sent) sent.Add(cmd);
            if (reply(cmd) is { } r)
                _ = Task.Run(async () =>
                {
                    var b = Encoding.ASCII.GetBytes(r);
                    var step = Math.Max(1, b.Length / fragments);
                    for (var i = 0; i < b.Length; i += step) { await Task.Delay(40); s!.Receive("up", b[i..Math.Min(b.Length, i + step)]); }
                });
            return Task.CompletedTask;
        });
        return (s, sent);
    }

    // QM-17: khoảng im lặng 1 000 ms (trước 300 ms). Các mẩu cách nhau 40 ms; máy CI 2 nhân tải nặng từng trễ > 260 ms giữa hai mẩu
    // → phiên dừng sớm còn 1 dòng (CI PR #64 hỏng 2 lần liên tiếp). Ý kiểm giữ nguyên: dừng khi im lặng ≥ gap, KHÔNG chờ hết thời gian chờ.
    [Fact] // có trả lời: gom đủ các mẩu, dừng khi im lặng ≥ gap (không chờ hết thời gian chờ)
    public async Task TraoDoi_DungKhiImLang()
    {
        var (s, sent) = Session(_ => "<<!01,01,MES:01,1,26/11/26,10:05:02,0000240000;\r\n<<!01,01,MES:01,5,26/11/26,10:05:02,0000003000;\r\n", 4);
        var r = await s.ExchangeAsync("up", "down", AceAdl200a.Command(1), 10_000, 1_000, CancellationToken.None);
        Assert.Equal(2, r.Lines.Count);
        Assert.InRange(r.Ms, 1_000, 6_000);
        Assert.Equal([">>?1,1,MEA;\r"], sent);
    }

    [Fact] // NAK: dừng ngay; không trả lời: hết thời gian chờ, không dòng nào; byte về khi không hỏi = "không yêu cầu"
    public async Task TraoDoi_NakVaHetGio()
    {
        var (s, _) = Session(c => c.Contains("MEA") ? "<<!01,01,NAK:04;" : null, 1);
        // TL-25: khoảng im lặng 20 s, thời gian chờ 30 s – NAK phải dừng NGAY nên Ms ≪ 20 000. Bản cũ (gap 2 s, kiểm Ms < 2 000) hỏng khi máy CI bận.
        var nak = await s.ExchangeAsync("up", "down", AceAdl200a.Command(1), 30_000, 20_000, CancellationToken.None);
        Assert.Equal(["<<!01,01,NAK:04;"], nak.Lines);
        Assert.True(nak.Ms < 15_000, $"NAK không dừng ngay: {nak.Ms} ms");
        var silent = await s.ExchangeAsync("up", "down", AceAdl200a.Command(1, "GDD"), 400, 100, CancellationToken.None);
        Assert.Empty(silent.Lines);
        // RS-11: cận dưới = đã chờ đủ thời gian; cận trên chỉ để bắt «treo» – máy CI bận (nhiều test song song) từng đo 2 139 ms → nới 10 s
        Assert.InRange(silent.Ms, 400, 10_000);
        s.Receive("up", Encoding.ASCII.GetBytes("abcde"));
        Assert.Equal(5, s.Unsolicited("up"));
    }

    /// <summary>RS-23: SDD gửi lúc 23:59:5x, STT lúc 00:00:0x → logger thành «ngày cũ 00:00» (lùi 24 h) → phải gửi lại SDD ngày mới trước SVE.</summary>
    [Theory]
    [InlineData("2026-12-22T23:59:51", "2026-12-23T00:00:02", true)]
    [InlineData("2026-12-22T10:00:01", "2026-12-22T10:00:12", false)]
    [InlineData("2026-12-31T23:59:59", "2027-01-01T00:00:10", true)]
    public void ChinhGio_QuaNuaDem_GuiLaiNgay(string sdd, string stt, bool resend) =>
        Assert.Equal(resend, UsrM100.DateRolled(DateTime.Parse(sdd), DateTime.Parse(stt)));
}
