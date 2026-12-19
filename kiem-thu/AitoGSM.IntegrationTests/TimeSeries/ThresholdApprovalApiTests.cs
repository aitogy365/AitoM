using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoGSM.Api.Access;
using AitoGSM.Api.CanhBao;
using AitoGSM.Domain.Alarms;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AitoGSM.IntegrationTests.TimeSeries;

/// <summary>
/// GD-4 (hồ sơ giao diện v3 – 4.2, 44–48): Cài ngưỡng – Lưu nháp · Gửi phê duyệt · người duyệt phải khác người lập (khi có ≥ 2 quản trị);
/// căn cứ bắt buộc; hiệu lực không lùi về quá khứ. Ngưỡng là DỮ LIỆU THỬ.
/// </summary>
public sealed class ThresholdApprovalApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private AitoApiFactory _api = null!;
    public Task InitializeAsync() { _api = new AitoApiFactory(fx.ConnectionString, new Dictionary<string, string> { ["Alarms:WorkerEnabled"] = "false" }); return Task.CompletedTask; }
    public async Task DisposeAsync() => await _api.DisposeAsync();

    private async Task<HttpClient> User(Account a)
    {
        var c = _api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(W(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(a.Email, SeedData.Password)))).StatusCode);
        return c;
    }
    private static HttpRequestMessage W(HttpMethod m, string url, object? body = null)
    {
        var r = new HttpRequestMessage(m, url) { Content = body is null ? null : JsonContent.Create(body) };
        r.Headers.Add(UserAuth.CsrfHeader, "1");
        return r;
    }
    private static async Task<JsonElement> Ok(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return r.StatusCode == HttpStatusCode.NoContent ? default : await r.Content.ReadFromJsonAsync<JsonElement>();
    }
    private async Task SetAdmin2(bool active)
    {
        using var scope = _api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var acc = await db.Accounts.SingleOrDefaultAsync(a => a.AccountId == fx.Seed.Admin2.AccountId);
        if (acc is null) { if (!active) return; db.Accounts.Add(fx.Seed.Admin2); }
        else acc.Status = active ? "active" : "disabled";
        await db.SaveChangesAsync();
    }

    private static readonly ThresholdLevel[] Lv = [new("YELLOW", 1, "Vàng", ThresholdKinds.Absolute, [new(">", 260)], ConsecutiveValidCount: 3, AckMinutes: 1440),
                                                   new("RED", 3, "Đỏ", ThresholdKinds.Absolute, [new(">", 340)], Immediate: true, AckMinutes: 30)];
    private string Rules => $"/api/v1/projects/{fx.Seed.Project}/alarm-rules";
    private string Status(JsonElement r) => r.GetProperty("status").GetString()!;

    [Fact]
    public async Task LuuNhap_GuiDuyet_NguoiDuyetKhacNguoiLap()
    {
        var a = await User(fx.Seed.Admin);
        var future = DateTimeOffset.UtcNow.AddMinutes(10);
        // Căn cứ bắt buộc khi lưu theo luồng mới
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, Rules,
            new CreateRuleRequest(fx.Seed.Measurement, [.. Lv], future, null, " ", null, Mode: "DRAFT")))).StatusCode);
        // Hiệu lực không được lùi về quá khứ
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, Rules,
            new CreateRuleRequest(fx.Seed.Measurement, [.. Lv], DateTimeOffset.UtcNow.AddHours(-2), null, "QCVN thử", null, Mode: "SUBMIT")))).StatusCode);

        // Lưu nháp: chưa có hiệu lực
        var draft = await Ok(await a.SendAsync(W(HttpMethod.Post, Rules, new CreateRuleRequest(fx.Seed.Measurement, [.. Lv], future, null, "Hồ sơ thiết kế – bảng 4.2 (THỬ)", null, Mode: "DRAFT"))));
        Assert.Equal("DRAFT", Status(draft));
        var id = draft.GetProperty("ruleId").GetGuid();

        // Gửi phê duyệt
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/alarm-rules/{id}/submit")));
        Assert.Equal("PENDING", (await a.GetFromJsonAsync<List<RuleDto>>(Rules))!.Single(x => x.RuleId == id).Status);

        // Khách hàng không duyệt được
        var v = await User(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Post, $"/api/v1/alarm-rules/{id}/approve"))).StatusCode);

        await SetAdmin2(true);
        try
        {
            // ≥ 2 quản trị: người lập không tự duyệt
            var self = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/alarm-rules/{id}/approve"));
            Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
            Assert.Contains("SEPARATION_OF_DUTIES", await self.Content.ReadAsStringAsync());
            var b = await User(fx.Seed.Admin2);
            await Ok(await b.SendAsync(W(HttpMethod.Post, $"/api/v1/alarm-rules/{id}/approve")));
            var rule = (await a.GetFromJsonAsync<List<RuleDto>>(Rules))!.Single(x => x.RuleId == id);
            Assert.Equal("ACTIVE", rule.Status);
            Assert.Equal(fx.Seed.Admin2.AccountId.ToString(), rule.ApprovedBy);

            // Trả lại: bản gửi duyệt về nháp, kèm lý do
            var p2 = await Ok(await a.SendAsync(W(HttpMethod.Post, Rules, new CreateRuleRequest(fx.Seed.Measurement, [.. Lv], future.AddDays(1), null, "Căn cứ THỬ 2", null, Mode: "SUBMIT"))));
            Assert.Equal("PENDING", Status(p2));
            var id2 = p2.GetProperty("ruleId").GetGuid();
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await b.SendAsync(W(HttpMethod.Post, $"/api/v1/alarm-rules/{id2}/reject", new ReasonBody(" ")))).StatusCode);
            await Ok(await b.SendAsync(W(HttpMethod.Post, $"/api/v1/alarm-rules/{id2}/reject", new ReasonBody("Thiếu căn cứ điều khoản"))));
            Assert.Equal("DRAFT", (await a.GetFromJsonAsync<List<RuleDto>>(Rules))!.Single(x => x.RuleId == id2).Status);
        }
        finally { await SetAdmin2(false); }
    }
}
