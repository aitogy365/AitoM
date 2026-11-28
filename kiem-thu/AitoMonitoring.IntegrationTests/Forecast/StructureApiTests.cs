using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AitoMonitoring.Api.Access;
using AitoMonitoring.Api.DuBao;
using AitoMonitoring.Infrastructure.Persistence;
using AitoMonitoring.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AitoMonitoring.IntegrationTests.Forecast;

/// <summary>Nền phân tích – dự báo FC_001 (G1-DOT1/02 §2: F1, F2, F5, F6 bất biến, xóa vĩnh viễn). Dữ liệu HƯ CẤU.</summary>
public sealed class StructureApiTests(PostgresFixture fx) : IClassFixture<PostgresFixture>
{
    private async Task<HttpClient> User(Account a)
    {
        var c = fx.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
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

    /// <summary>Phép đo độ dài (m) hư cấu trong dự án gieo.</summary>
    private async Task<Guid> LengthMeasurement(Guid project, string code)
    {
        await using var db = fx.CreateDb();
        var q = await db.QuantityDefinitions.FirstOrDefaultAsync(x => x.Dimension == "length" && x.CanonicalUnit == "m");
        if (q is null) { q = new QuantityDefinition { QuantityId = Guid.CreateVersion7(), Code = "LENGTH_M_HC_" + Guid.NewGuid().ToString("N")[..4], Dimension = "length", CanonicalUnit = "m" }; db.QuantityDefinitions.Add(q); }
        var m = new Measurement { MeasurementId = Guid.CreateVersion7(), ProjectId = project, QuantityId = q.QuantityId, Code = code };
        db.Measurements.Add(m);
        await db.SaveChangesAsync();
        return m.MeasurementId;
    }

    [PostgresFact]
    public async Task HoSoCongTrinh_PhienBan_QuyenXem()
    {
        var a = await User(fx.Seed.Admin); var v = await User(fx.Seed.Viewer); var o = await User(fx.Seed.Outsider);
        var p = fx.Seed.Project;
        var created = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/structures",
            new StructureRequest("EMBANKMENT_SOFT_GROUND", "Nền đắp Km 12+300", "Hòn Dấu – VN-2000", "EPSG:3405", JsonDocument.Parse("""{"tuyen":"QL1","lyTrinh":"Km12+300"}""").RootElement, "Khai báo"))));
        var sid = created.GetProperty("structureId").GetGuid();
        Assert.Equal(1, created.GetProperty("revision").GetInt32());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/structures", new StructureRequest("XYZ", "Sai", null, null, null, null)))).StatusCode);
        var rev = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/structures/{sid}/versions", new StructureRequest("EMBANKMENT_SOFT_GROUND", "Nền đắp Km 12+300 (sửa)", "Hòn Dấu – VN-2000", null, null, "Sửa tên"))));
        Assert.Equal(2, rev.GetProperty("revision").GetInt32());
        var hist = await a.GetFromJsonAsync<StructureDto[]>($"/api/v1/structures/{sid}/history");
        Assert.Equal(2, hist!.Length);
        Assert.Single(hist, h => h.Current);
        var listV = await v.GetFromJsonAsync<StructureDto[]>($"/api/v1/projects/{p}/structures");
        Assert.Contains(listV!, s => s.StructureId == sid && s.Name.EndsWith("(sửa)"));
        Assert.Equal(HttpStatusCode.Forbidden, (await v.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/structures", new StructureRequest("TANK", "x", null, null, null, null)))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await o.GetAsync($"/api/v1/projects/{p}/structures")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await o.GetAsync($"/api/v1/structures/{sid}/history")).StatusCode);
    }

    [PostgresFact]
    public async Task VaiTroChuoi_KiemThuNguyen_ThayThe_KhongChongLan()
    {
        var a = await User(fx.Seed.Admin);
        var p = fx.Seed.Project;
        var len = await LengthMeasurement(p, "ML-HC-" + Guid.NewGuid().ToString("N")[..4]);
        // phép đo tần số (Hz) không làm vai trò lún được
        var bad = await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/series-roles", new SeriesRoleRequest(fx.Seed.Measurement, "SETTLEMENT")));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bad.StatusCode);
        Assert.Contains("INVALID_UNIT", await bad.Content.ReadAsStringAsync());
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/series-roles", new SeriesRoleRequest(len, "MARK_ELEVATION", GroupCode: "Tuyến A"))));
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/series-roles", new SeriesRoleRequest(len, "SETTLEMENT", Reason: "Đổi vai trò"))));
        var roles = await a.GetFromJsonAsync<SeriesRoleDto[]>($"/api/v1/projects/{p}/series-roles");
        var mine = Assert.Single(roles!, r => r.MeasurementId == len);
        Assert.Equal("SETTLEMENT", mine.Role);
        Assert.Equal("m", mine.Unit);
        // mốc chưa duyệt / không tồn tại → từ chối
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/series-roles", new SeriesRoleRequest(len, "SETTLEMENT", BaselineId: Guid.NewGuid())))).StatusCode);
        // phép đo khác dự án → từ chối
        var other = await LengthMeasurement(fx.Seed.OtherProject, "X-" + Guid.NewGuid().ToString("N")[..4]);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/series-roles", new SeriesRoleRequest(other, "SETTLEMENT")))).StatusCode);
        // ràng buộc CSDL: hai vai trò hiệu lực chồng thời gian bị chặn
        await using var db = fx.CreateDb();
        db.SeriesRoleSet.Add(new SeriesRole { RoleId = Guid.CreateVersion7(), ProjectId = p, MeasurementId = len, Role = "LOAD", EffectiveFrom = DateTimeOffset.UnixEpoch, RecordedAt = DateTimeOffset.UtcNow, CreatedBy = "kt", ChangeReason = "chồng" });
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Contains("ex_series_role_no_overlap", ex.InnerException!.Message);
        // bỏ vai trò = đóng phiên bản
        Assert.Equal(HttpStatusCode.NoContent, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/series-roles/{mine.RoleId}/remove", new RemoveRequest("thử")))).StatusCode);
        Assert.DoesNotContain(await a.GetFromJsonAsync<SeriesRoleDto[]>($"/api/v1/projects/{p}/series-roles") ?? [], r => r.MeasurementId == len);
    }

    [PostgresFact]
    public async Task NhatKyTai_TaoSuaBo()
    {
        var a = await User(fx.Seed.Admin); var v = await User(fx.Seed.Viewer);
        var p = fx.Seed.Project;
        var t = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var fill = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/load-events", new LoadEventRequest("FILL", t, t.AddDays(20), 2.5, "m", null, null, "Đắp lớp 1", null))));
        await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/load-events", new LoadEventRequest("HOLD", t.AddDays(20), null, null, null, null, null, "Giữ tải", null))));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/load-events", new LoadEventRequest("FILL", t, t.AddDays(-1), null, null, null, null, null, null)))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.SendAsync(W(HttpMethod.Post, $"/api/v1/projects/{p}/load-events", new LoadEventRequest("FILL", t, null, 3, null, null, null, null, null)))).StatusCode); // thiếu đơn vị
        var fid = fill.GetProperty("eventId").GetGuid();
        var rev = await Ok(await a.SendAsync(W(HttpMethod.Post, $"/api/v1/load-events/{fid}/revise", new LoadEventRequest("FILL", t, t.AddDays(21), 2.6, "m", null, null, "Đắp lớp 1 (sửa)", "Số liệu nhật ký"))));
        var list = await v.GetFromJsonAsync<LoadEventDto[]>($"/api/v1/projects/{p}/load-events");
        Assert.DoesNotContain(list!, e => e.EventId == fid);
        Assert.Contains(list!, e => e.EventId == rev.GetProperty("eventId").GetGuid() && e.Value == 2.6);
        await using var db = fx.CreateDb();
        Assert.Equal(rev.GetProperty("eventId").GetGuid(), (await db.LoadEvents.SingleAsync(e => e.EventId == fid)).SupersededBy); // lịch sử còn
    }

    [PostgresFact]
    public async Task MoHinh_DuBao_BatBien_TriggerChan()
    {
        await using var db = fx.CreateDb();
        var m = await LengthMeasurement(fx.Seed.Project, "BB-" + Guid.NewGuid().ToString("N")[..4]);
        var mv = new ModelVersion
        {
            ModelId = Guid.CreateVersion7(), ProjectId = fx.Seed.Project, Problem = "SETTLEMENT_EMBANKMENT", Algorithm = "ASAOKA", AlgorithmVersion = "ASAOKA-R02-1.0.0",
            MeasurementId = m, WindowFrom = DateTimeOffset.UnixEpoch, WindowTo = DateTimeOffset.UtcNow, Params = JsonDocument.Parse("{}"), DataCutoff = DateTimeOffset.UtcNow,
            InputFingerprint = "x", Result = JsonDocument.Parse("""{"b1":0.8}"""), ValidStatus = "MODEL_UNVALIDATED", ApprovalStatus = "DRAFT", CreatedBy = "kt", CreatedAt = DateTimeOffset.UtcNow,
        };
        db.ModelVersions.Add(mv);
        await db.SaveChangesAsync();
        await using var cn = new NpgsqlConnection(fx.ConnectionString);
        await cn.OpenAsync();
        async Task Exec(string sql) { await using var c = new NpgsqlCommand(sql, cn); c.Parameters.AddWithValue("id", mv.ModelId); await c.ExecuteNonQueryAsync(); }
        await Exec("UPDATE fc.model_version SET approval_status = 'APPROVED', approved_by = 'kt2', approved_at = now() WHERE model_id = @id"); // được phép
        var e1 = await Assert.ThrowsAsync<PostgresException>(() => Exec("UPDATE fc.model_version SET result = '{\"b1\":0.9}' WHERE model_id = @id"));
        Assert.Contains("bất biến", e1.MessageText);
        await Assert.ThrowsAsync<PostgresException>(() => Exec("DELETE FROM fc.model_version WHERE model_id = @id"));
    }

    [PostgresFact]
    public async Task XoaVinhVien_DuAn_XoaCaBangFc()
    {
        await using var db = fx.CreateDb();
        var pid = Guid.CreateVersion7();
        db.Projects.Add(new Project { ProjectId = pid, CustomerId = fx.Seed.Customer, Code = "DA-XVV-" + Guid.NewGuid().ToString("N")[..4], Name = "Dự án xóa", Timezone = "Asia/Ho_Chi_Minh" });
        await db.SaveChangesAsync();
        var m = await LengthMeasurement(pid, "XVV-1");
        db.StructureProfiles.Add(new StructureProfile { VersionId = Guid.CreateVersion7(), StructureId = Guid.CreateVersion7(), ProjectId = pid, Kind = "TANK", Name = "Bồn", Params = JsonDocument.Parse("{}"), RecordedAt = DateTimeOffset.UtcNow, CreatedBy = "kt", ChangeReason = "x" });
        db.SeriesRoleSet.Add(new SeriesRole { RoleId = Guid.CreateVersion7(), ProjectId = pid, MeasurementId = m, Role = "SETTLEMENT", EffectiveFrom = DateTimeOffset.UnixEpoch, RecordedAt = DateTimeOffset.UtcNow, CreatedBy = "kt", ChangeReason = "x" });
        db.LoadEvents.Add(new LoadEvent { EventId = Guid.CreateVersion7(), ProjectId = pid, Kind = "LOAD", StartAt = DateTimeOffset.UtcNow, RecordedAt = DateTimeOffset.UtcNow, CreatedBy = "kt", ChangeReason = "x" });
        var mv = new ModelVersion
        {
            ModelId = Guid.CreateVersion7(), ProjectId = pid, Problem = "P", Algorithm = "ASAOKA", AlgorithmVersion = "v", MeasurementId = m, WindowFrom = DateTimeOffset.UnixEpoch, WindowTo = DateTimeOffset.UtcNow,
            Params = JsonDocument.Parse("{}"), DataCutoff = DateTimeOffset.UtcNow, InputFingerprint = "f", Result = JsonDocument.Parse("{}"), ValidStatus = "MODEL_UNVALIDATED", ApprovalStatus = "DRAFT", CreatedBy = "kt", CreatedAt = DateTimeOffset.UtcNow,
        };
        db.ModelVersions.Add(mv);
        await db.SaveChangesAsync();
        db.ForecastRuns.Add(new ForecastRun { RunId = Guid.CreateVersion7(), ProjectId = pid, ModelId = mv.ModelId, OriginAt = DateTimeOffset.UtcNow, Status = "EXPERIMENTAL_FORECAST", Series = JsonDocument.Parse("[]"), Outputs = JsonDocument.Parse("{}"), Warnings = JsonDocument.Parse("[]"), CreatedBy = "kt", CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        await using (var cn = new NpgsqlConnection(fx.ConnectionString))
        {
            await cn.OpenAsync();
            await using var tx = await cn.BeginTransactionAsync();
            await using var c = new NpgsqlCommand("SELECT ops.xoa_vinh_vien('PROJECT', @p)", cn, tx);
            c.Parameters.AddWithValue("p", pid);
            var backup = (string)(await c.ExecuteScalarAsync())!;
            Assert.Contains("fc.model_version", backup);
            Assert.Contains("fc.forecast_run", backup);
            await tx.CommitAsync();
        }
        await using var db2 = fx.CreateDb();
        Assert.False(await db2.StructureProfiles.IgnoreQueryFilters().AnyAsync(x => x.ProjectId == pid));
        Assert.False(await db2.SeriesRoleSet.IgnoreQueryFilters().AnyAsync(x => x.ProjectId == pid));
        Assert.False(await db2.ModelVersions.IgnoreQueryFilters().AnyAsync(x => x.ProjectId == pid));
        Assert.False(await db2.ForecastRuns.IgnoreQueryFilters().AnyAsync(x => x.ProjectId == pid));
        Assert.False(await db2.Projects.IgnoreQueryFilters().AnyAsync(x => x.ProjectId == pid));
    }
}
