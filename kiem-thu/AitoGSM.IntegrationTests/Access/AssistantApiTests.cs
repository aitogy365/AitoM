using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Domain.Access;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace AitoMonitoring.IntegrationTests.Access;

/// <summary>Trợ lý (29/11/2026): AI là dịch vụ trả phí theo khách hàng; không có khóa API → mọi người dùng ngoại tuyến; quyền quản trị bật/tắt.</summary>
public sealed class AssistantApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private async Task<HttpClient> LoginAs(Account a)
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true, AllowAutoRedirect = false });
        c.DefaultRequestHeaders.Add(UserAuth.CsrfHeader, "1");
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(a.Email, SeedData.Password))).StatusCode);
        return c;
    }

    [PostgresFact]
    public async Task Without_api_key_everyone_is_offline_and_ask_returns_402()
    {
        var v = await LoginAs(fx.Seed.Viewer);
        var st = await (await v.GetAsync("/api/v1/assistant/status")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(st.GetProperty("ai").GetBoolean());
        var ask = await v.PostAsJsonAsync("/api/v1/assistant/ask", new { question = "làm sao thêm cảm biến", route = "ban-do" });
        Assert.Equal((HttpStatusCode)402, ask.StatusCode);
        Assert.Contains("AI_NOT_ENABLED", await ask.Content.ReadAsStringAsync());
    }

    [PostgresFact]
    public async Task Only_admin_manages_plans_and_customer_entitlement_is_stored_and_audited()
    {
        var viewer = await LoginAs(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/api/v1/assistant/plans")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PutAsJsonAsync($"/api/v1/customers/{fx.Seed.Customer}/assistant", new { until = DateTimeOffset.UtcNow.AddDays(30) })).StatusCode);

        var admin = await LoginAs(fx.Seed.Admin);
        var until = DateTimeOffset.UtcNow.AddDays(30);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"/api/v1/customers/{fx.Seed.Customer}/assistant", new { until })).StatusCode);
        var plans = await (await admin.GetAsync("/api/v1/assistant/plans")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(plans.GetProperty("configured").GetBoolean());
        var row = plans.GetProperty("customers").EnumerateArray().Single(c => c.GetProperty("customerId").GetGuid() == fx.Seed.Customer);
        Assert.True(row.GetProperty("active").GetBoolean());
        await using var db = fx.CreateDb();
        Assert.True(await db.AuditEvents.AnyAsync(a => a.Action == "customer.assistant_ai" && a.TargetId == fx.Seed.Customer));
        // tắt lại
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"/api/v1/customers/{fx.Seed.Customer}/assistant", new { until = (DateTimeOffset?)null })).StatusCode);
    }

    [PostgresFact]
    public async Task Unanswered_and_rated_questions_are_logged_without_account_and_only_admin_reads_them()
    {
        var v = await LoginAs(fx.Seed.Viewer);
        Assert.Equal(HttpStatusCode.NoContent, (await v.PostAsJsonAsync("/api/v1/assistant/feedback", new { question = "câu hỏi lạ chưa có trong tri thức", route = "du-lieu", matched = (string?)null, mode = "offline" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await v.PostAsJsonAsync("/api/v1/assistant/feedback", new { question = "đặt ngưỡng", route = "ban-do", matched = "dat-nguong", score = 20.5, helpful = false, mode = "offline" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await v.GetAsync("/api/v1/assistant/questions")).StatusCode);
        var admin = await LoginAs(fx.Seed.Admin);
        var q = await (await admin.GetAsync("/api/v1/assistant/questions?days=7")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(q.GetProperty("unanswered").GetInt32() >= 1);
        Assert.True(q.GetProperty("down").GetInt32() >= 1);
        await using var db = fx.CreateDb();
        Assert.All(await db.AssistantQuestions.ToListAsync(), x => Assert.Equal("viewer", x.Role));
    }
}
