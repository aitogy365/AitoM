using System.Net;
using System.Net.Sockets;
using System.Text;
using AitoMonitoring.Contracts.Camera;
using AitoMonitoring.Domain.Camera;
using AitoMonitoring.GiaLap;

namespace AitoMonitoring.UnitTests.Camera;

/// <summary>AitoCamera R04 – lõi: phạm vi mạng (AT-20), ONVIF/RTSP theo ví dụ chuẩn, sổ hãng, và camera giả lập chạy thật trong tiến trình.</summary>
public sealed class CameraCoreTests
{
    private static readonly string[] Lan = ["192.168.1.0/24"];

    [Theory] // AT-20 chống SSRF / quét ngoài phạm vi
    [InlineData("192.168.1.64", 80, true)]
    [InlineData("192.168.1.64", 554, true)]
    [InlineData("192.168.1.64", 22, false)]          // cổng không phải camera
    [InlineData("192.168.2.64", 80, false)]          // ngoài mạng con máy thu thập
    [InlineData("127.0.0.1", 80, false)]             // loopback
    [InlineData("169.254.169.254", 80, false)]       // metadata đám mây
    [InlineData("8.8.8.8", 80, false)]               // Internet
    [InlineData("239.255.255.250", 80, false)]       // multicast
    [InlineData("camera.local", 80, false)]          // tên miền – không phân giải (chống DNS rebinding)
    [InlineData("192.168.1.255", 80, false)]         // broadcast
    public void NetScope_OnlyPrivateLanCameraPorts(string host, int port, bool ok) => Assert.Equal(ok, NetScope.Check(host, port, Lan) is null);

    [Fact]
    public void NetScope_MaskHidesHost()
    {
        Assert.Equal("192.168.1.•••", NetScope.Mask("192.168.1.64"));
        Assert.True(NetScope.InCidr(IPAddress.Parse("10.1.2.3"), "10.0.0.0/8"));
        Assert.False(NetScope.TryParseCidr("10.0.0.0/4", out _, out _)); // mạng quá rộng
    }

    [Fact] // ví dụ trong ONVIF Application Programmer's Guide (UsernameToken PasswordDigest)
    public void Onvif_PasswordDigest_MatchesSpecExample() =>
        Assert.Equal("tuOSpGlFlIXsozq4HFNeeGeFLEI=", Onvif.Digest(Convert.FromBase64String("LKqI6G/AikKCQrN0zqZFlg=="), "2010-09-16T07:50:45Z", "userpassword"));

    [Fact] // RFC 2617 §3.5
    public void Rtsp_Digest_MatchesRfc2617Example()
    {
        var a = Rtsp.Authorization("Digest realm=\"testrealm@host.com\", qop=\"auth,auth-int\", nonce=\"dcd98b7102dd2f0e8b11d0f600bfb0c093\", opaque=\"5ccc069c403ebaf9f0171e9517f40e41\"",
            "GET", "/dir/index.html", "Mufasa", "Circle Of Life", "0a4f113b");
        Assert.Contains("response=\"6629fae49393a05397450978507c4ef1\"", a);
    }

    [Fact]
    public void Rtsp_SdpCodec()
    {
        Assert.Equal("H264", Rtsp.VideoCodec("v=0\r\nm=audio 0 RTP/AVP 0\r\nm=video 0 RTP/AVP 96\r\na=rtpmap:96 H264/90000\r\n"));
        Assert.Equal("H265", Rtsp.VideoCodec("m=video 0 RTP/AVP 98\na=rtpmap:98 H265/90000\n"));
        Assert.Equal("MJPEG", Rtsp.VideoCodec("m=video 0 RTP/AVP 26\n"));
        Assert.Null(Rtsp.VideoCodec("m=audio 0 RTP/AVP 0\n"));
        Assert.False(Rtsp.BrowserPlayable("MJPEG"));
        Assert.Equal("rtsp://api:20001/Streaming/Channels/102?x=1", Rtsp.Rehost("rtsp://192.168.1.64:554/Streaming/Channels/102?x=1", "api", 20001));
        Assert.DoesNotContain("AitoSim", Rtsp.Rehost(Rtsp.WithCredentials("rtsp://192.168.1.64/x", "u", "AitoSim"), "h", 1)); // rehost bỏ tài khoản
    }

    [Fact] // AC-HIK-01 / AC-DAH-01 / AC-KBV-01 / AC-IMO-01
    public void Brands_GuessAndRtspTemplates()
    {
        Assert.Equal(Brands.Hikvision, Brands.Guess(["onvif://www.onvif.org/hardware/DS-2CD2043G2-I"]));
        Assert.Equal(Brands.Dahua, Brands.Guess(["Dahua", "IPC-HFW1230S"]));
        Assert.Equal(Brands.Kbvision, Brands.Guess(["KBVISION", "KX-2011N2"]));
        Assert.Equal(Brands.Onvif, Brands.Guess(["AITO-SIM-CAM"]));
        Assert.Equal("/Streaming/Channels/102", Brands.RtspPaths(Brands.Hikvision, 1, true)[0]);
        Assert.Equal("/cam/realmonitor?channel=3&subtype=0", Brands.RtspPaths(Brands.Dahua, 3, false)[0]);
        Assert.Empty(Brands.RtspPaths(Brands.Onvif, 1, false)); // không dò đoán đường dẫn
        Assert.Equal("Camera A", Brands.FromScopes(["onvif://www.onvif.org/name/Camera%20A"], "name"));
    }

    [Fact] // NVR: mỗi nguồn video = một kênh; luồng chính = độ phân giải lớn nhất
    public void Onvif_ProfilesGroupedByChannel()
    {
        var xml = "<s:Envelope xmlns:s=\"http://www.w3.org/2003/05/soap-envelope\"><s:Body><GetProfilesResponse>" +
                  P("p1", "VS1", 1920, 1080) + P("p2", "VS1", 640, 360) + P("p3", "VS2", 1280, 720) + "</GetProfilesResponse></s:Body></s:Envelope>";
        var ch = Onvif.Channels(Onvif.ParseProfiles(xml));
        Assert.Equal(2, ch.Count);
        Assert.Equal("p1", ch[0].Main.Token); Assert.Equal("p2", ch[0].Sub!.Token); Assert.Null(ch[1].Sub);
        static string P(string t, string src, int w, int h) => $"<Profiles token=\"{t}\"><Name>{t}</Name><VideoSourceConfiguration><SourceToken>{src}</SourceToken></VideoSourceConfiguration>" +
            $"<VideoEncoderConfiguration><Encoding>H264</Encoding><Resolution><Width>{w}</Width><Height>{h}</Height></Resolution></VideoEncoderConfiguration></Profiles>";
    }

    [Fact]
    public void Onvif_FaultNotAuthorized_IsAuthFailed() =>
        Assert.Equal(CamError.AuthFailed, Onvif.FaultCode("<s:Envelope xmlns:s=\"http://www.w3.org/2003/05/soap-envelope\"><s:Body><s:Fault><s:Code><s:Value>s:Sender</s:Value>" +
                                                          "<s:Subcode><s:Value>ter:NotAuthorized</s:Value></s:Subcode></s:Code></s:Fault></s:Body></s:Envelope>"));

    [Fact]
    public void WsDiscovery_ParsesProbeMatch()
    {
        var xml = "<e:Envelope xmlns:e=\"http://www.w3.org/2003/05/soap-envelope\" xmlns:d=\"http://schemas.xmlsoap.org/ws/2005/04/discovery\" xmlns:a=\"http://schemas.xmlsoap.org/ws/2004/08/addressing\"><e:Body><d:ProbeMatches><d:ProbeMatch>" +
                  "<a:EndpointReference><a:Address>urn:uuid:1</a:Address></a:EndpointReference><d:Scopes>onvif://www.onvif.org/name/X onvif://www.onvif.org/hardware/DS-2CD</d:Scopes>" +
                  "<d:XAddrs>http://192.168.1.64/onvif/device_service</d:XAddrs></d:ProbeMatch></d:ProbeMatches></e:Body></e:Envelope>";
        var d = Assert.Single(WsDiscovery.ParseMatches(xml, "192.168.1.64"));
        Assert.Equal("urn:uuid:1", d.EndpointRef); Assert.Equal(2, d.Scopes.Count);
        Assert.Empty(WsDiscovery.ParseMatches("<không phải xml", "1.1.1.1"));
    }

    [Fact] // AC-RECOVER-01: lùi hàm mũ có trần + nhiễu
    public void Backoff_ExponentialCappedJitter()
    {
        var r = new Random(1);
        for (var i = 0; i < 30; i++) { var d = Backoff.Delay(i, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(30), r); Assert.InRange(d.TotalMinutes, 0.5, 30); }
        Assert.True(CamError.Permanent(CamError.AuthFailed)); Assert.False(CamError.Permanent(CamError.Timeout));
    }

    [Fact] // bộ mã hóa giả lập: SPS đúng hồ sơ Baseline mức 3.0, không có mã khởi đầu giả trong NAL
    public void Simulator_H264_NalsWellFormed()
    {
        var sps = H264Pcm.Sps(320, 240); Assert.Equal(0x67, sps[0]); Assert.Equal(66, sps[1]); Assert.Equal(30, sps[3]);
        var idr = H264Pcm.Idr(160, 112, Frame.Luma(160, 112, 1, 0, 0), 1);
        Assert.Equal(0x65, idr[0]);
        for (var i = 0; i + 2 < idr.Length; i++) Assert.False(idr[i] == 0 && idr[i + 1] == 0 && idr[i + 2] <= 2, $"mã khởi đầu giả tại {i}");
        Assert.True(idr.Length > 70 * 384); // 70 macroblock I_PCM
        var jpg = Jpeg.Encode(320, 240, Frame.Luma(320, 240, 1, 0, 0));
        Assert.Equal([0xFF, 0xD8], jpg[..2]); Assert.Equal([0xFF, 0xD9], jpg[^2..]);
    }

    private static int FreePort() { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); var p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }

    [Fact] // camera giả lập trong tiến trình: ONVIF (không đăng nhập → chỉ giờ; sai mật khẩu → NotAuthorized; đúng → hồ sơ), RTSP Digest → H264
    public async Task Simulator_OnvifAndRtsp_EndToEnd()
    {
        int hp = FreePort(), rp = FreePort();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var run = CameraGiaLap.RunAsync(new CameraGiaLap.Config(hp, rp, "aito", "pw-123", "Cam test", Discovery: false), cts.Token);
        await Task.Delay(300);
        using var http = new HttpClient();
        async Task<string> Soap(string body, string? user, string? pass)
        {
            var c = new StringContent(Onvif.Envelope(body, user, pass, DateTimeOffset.UtcNow), Encoding.UTF8, "application/soap+xml");
            var r = await http.PostAsync($"http://127.0.0.1:{hp}/onvif/device_service", c); return await r.Content.ReadAsStringAsync();
        }
        Assert.NotNull(Onvif.ParseSystemTime(await Soap(Onvif.GetSystemDateAndTime, null, null)));
        Assert.Equal(CamError.AuthFailed, Onvif.FaultCode(await Soap(Onvif.GetDeviceInformation, "aito", "sai")));
        Assert.Equal("AITO-SIM", Onvif.ParseDeviceInfo(await Soap(Onvif.GetDeviceInformation, "aito", "pw-123")).Manufacturer);
        var ch = Assert.Single(Onvif.Channels(Onvif.ParseProfiles(await Soap(Onvif.GetProfiles, "aito", "pw-123"))));
        Assert.Equal("main", ch.Main.Token); Assert.Equal("sub", ch.Sub!.Token);
        var uri = Onvif.ParseUri(await Soap(Onvif.GetStreamUri("sub"), "aito", "pw-123"));
        Assert.EndsWith("/sub", uri);

        using var tcp = new TcpClient(); await tcp.ConnectAsync(IPAddress.Loopback, rp); var s = tcp.GetStream();
        var url = $"rtsp://127.0.0.1:{rp}/sub";
        async Task<RtspResponse> Ask(string req)
        {
            await s.WriteAsync(Encoding.UTF8.GetBytes(req)); var sb = new StringBuilder(); var buf = new byte[4096];
            while (true) { var n = await s.ReadAsync(buf); sb.Append(Encoding.UTF8.GetString(buf, 0, n)); if (Rtsp.TryParse(sb.ToString()) is { } r) return r; }
        }
        var r1 = await Ask(Rtsp.Describe(url, 1, null)); Assert.Equal(401, r1.Status);
        var wrong = await Ask(Rtsp.Describe(url, 2, Rtsp.Authorization(r1.Headers["WWW-Authenticate"], "DESCRIBE", url, "aito", "sai"))); Assert.Equal(401, wrong.Status);
        var ok = await Ask(Rtsp.Describe(url, 3, Rtsp.Authorization(r1.Headers["WWW-Authenticate"], "DESCRIBE", url, "aito", "pw-123")));
        Assert.Equal(200, ok.Status); Assert.Equal("H264", Rtsp.VideoCodec(ok.Body));
        await cts.CancelAsync();
        try { await run; } catch (OperationCanceledException) { }
    }
}
