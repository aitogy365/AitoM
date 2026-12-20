using System.Text.Json;
using AitoGSM.Api.BaoTri;
using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.Setup;
using AitoGSM.Infrastructure.Transfer;
using Microsoft.EntityFrameworkCore;

namespace AitoGSM.Api.ThietLap;

/// <summary>Gói nhập dự án: bản thiết lập (như trình hướng dẫn gửi lên), tên máy thu thập để gán, phiếu bảo trì đã làm (tùy chọn).</summary>
/// <remarks>20/12/2026 (bộ giả lập đập đất 150 VW): thêm tọa độ phẳng của điểm đo, tuyến quan trắc, bộ bản vẽ Đồ họa + vị trí trên mặt cắt, vai trò mực nước, tài khoản khách.</remarks>
public sealed record ImportBundle(ProjectPlan Plan, string? MachineHostname, List<ImportMaintenance>? Maintenance, ImportDamSafe? DamSafe = null,
    ImportCoordinates? Coordinates = null, List<ImportLine>? Lines = null, List<ImportDrawing>? Drawings = null, List<ImportRole>? Roles = null, ImportViewer? Viewer = null);
/// <summary>Dam Safe (30/11/2026): hồ sơ đập + cấu hình; cảm biến ghi theo TÊN ("sensor") – đổi sang phép đo kết quả kỹ thuật của điểm cùng tên khi nhập.</summary>
public sealed record ImportDamSafe(string Name, string Kind, string? VerticalDatum, JsonElement Config);
public sealed record ImportMaintenance(string DataloggerSerial, string Category, string Reason, DateTimeOffset From, DateTimeOffset To, string? Actions, string? Result, string? Assignee);

/// <summary>
/// Lệnh quản trị trên máy chủ (người có quyền root vào container – chủ dự án duyệt 27/11/2026 cho dự án mẫu chạy hoàn toàn trên VPS, không cần máy quản trị):
///   AITO_LY_DO="..." dotnet AitoGSM.Api.dll nhap-du-an &lt;tệp.json | -&gt;
/// Lưu bằng ĐÚNG hàm lưu của trình thiết lập (một giao dịch, cùng kiểm tra). Máy thu thập gán theo tên máy (máy CHƯA gán dự án, thấy gần nhất).
/// Dự án cùng mã đã có → không làm gì (chạy lại an toàn). Không in bí mật.
/// </summary>
public static class ImportProjectCli
{
    public const string Command = "nhap-du-an";
    private const string Actor = "cli-may-chu";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        var reason = Environment.GetEnvironmentVariable("AITO_LY_DO");
        if (args.Length < 2 || string.IsNullOrWhiteSpace(reason)) { Console.Error.WriteLine($"Cách dùng: AITO_LY_DO=\"lý do\" {Command} <tệp.json | ->"); return 2; }
        var text = args[1] == "-" ? await Console.In.ReadToEndAsync() : await File.ReadAllTextAsync(args[1]);
        var bundle = JsonSerializer.Deserialize<ImportBundle>(text, Json) ?? throw new InvalidOperationException("Tệp rỗng.");
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AitoDbContext>();
        var ct = CancellationToken.None;
        var plan = bundle.Plan;
        if (plan.Project.ProjectId is null && plan.Project.Code is { Length: > 0 } code
            && await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Code == code, ct) is { } exist)
        {
            Console.WriteLine($"Dự án {code} đã có ({exist.ProjectId}) – không làm gì.");
            return 0;
        }
        if (bundle.MachineHostname is { Length: > 0 } host)
        {
            var machine = await db.EdgeMachines.AsNoTracking().Where(m => m.Hostname.ToLower() == host.ToLower()) // máy đang phục vụ dự án khác vẫn nhận thêm (28/11/2026)
                .OrderByDescending(m => m.LastSeenAt).FirstOrDefaultAsync(ct);
            if (machine is null) { Console.Error.WriteLine($"Chưa thấy máy thu thập \"{host}\" (máy phải đang chạy và đã tự đăng ký)."); return 1; }
            plan = plan with
            {
                Dataloggers = plan.Dataloggers?.Select(l => l.Connection is { Kind: "COLLECTOR" } c ? l with { Connection = c with { MachineId = machine.MachineId } } : l).ToList(),
            };
        }
        if (bundle.Coordinates is { } coords)
        {
            var (withLl, cerr) = await ImportExtras.ApplyCoordinatesAsync(plan, coords, sp.GetRequiredService<AitoGSM.Infrastructure.GeoConvert.GcCatalog>(), ct);
            if (withLl is null) { Console.Error.WriteLine("Chưa lưu được: " + cerr); return 1; }
            plan = withLl;
        }
        var access = sp.GetRequiredService<AccessService>();
        var svc = sp.GetRequiredService<SensorSetupService>();
        var clock = sp.GetRequiredService<TimeProvider>();
        Guid projectId;
        try
        {
            var (pid, _, recalc) = await ProjectPlanEndpoints.SaveAsync(plan, db, svc, access, sp.GetRequiredService<TransferService>(), clock, Actor, "cli", ct, sp.GetRequiredService<AitoGSM.Infrastructure.Gateway.MqttSecret>());
            projectId = pid;
            if (recalc.Count > 0) await svc.RecalculateAsync(recalc, Actor, ct);
        }
        catch (SetupValidationException ex)
        {
            Console.Error.WriteLine("Chưa lưu được:");
            foreach (var e in ex.Errors) Console.Error.WriteLine(" - " + e);
            return 1;
        }
        access.Audit(Actor, "project.import_cli", "project", projectId, projectId, new { reason, machine = bundle.MachineHostname }, "cli");
        await db.SaveChangesAsync(ct);
        var n = 0;
        foreach (var m in bundle.Maintenance ?? [])
        {
            var w = await MaintenanceEndpoints.CompletedAsync(db, projectId, m, Actor, clock.GetUtcNow(), ct);
            if (w is null) { Console.Error.WriteLine($"Không thấy datalogger {m.DataloggerSerial} trong dự án – bỏ qua phiếu bảo trì."); continue; }
            access.Audit(Actor, "work_order.create", "work_order", w.WorkOrderId, projectId, new { w.Code, w.Category, w.TargetLabel, reason }, "cli");
            n++;
        }
        await db.SaveChangesAsync(ct);
        if (bundle.DamSafe is { } dsb) await AitoGSM.Api.DamSafe.DamSafeImport.RunAsync(db, projectId, dsb, Actor, clock.GetUtcNow(), ct);
        if (bundle.Drawings is { Count: > 0 } || bundle.Lines is { Count: > 0 } || bundle.Roles is { Count: > 0 } || bundle.Viewer is not null)
            foreach (var note in await ImportExtras.ApplyAsync(sp, projectId, bundle, Actor, reason, ct)) Console.Error.WriteLine(" - " + note);
        Console.WriteLine($"Đã tạo dự án {plan.Project.Name} ({projectId}){(n > 0 ? $", {n} phiếu bảo trì đã hoàn thành" : "")}{(bundle.DamSafe is null ? "" : ", hồ sơ Dam Safe")}.");
        return 0;
    }
}
