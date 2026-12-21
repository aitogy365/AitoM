using AitoGSM.Infrastructure.Access;
using AitoGSM.Infrastructure.Alarms;
using AitoGSM.Infrastructure.Persistence;
using AitoGSM.Infrastructure.TimeSeries;

namespace AitoGSM.Api.CanhBao;

/// <summary>
/// WEB-17: lệnh cài ngưỡng MẪU cho dự án giả lập (lõi: DemoThresholdSeeder – chỉ dự án mã «GIALAP…»).
///   dotnet AitoGSM.Api.dll nguong-mau &lt;MÃ DỰ ÁN GIẢ LẬP&gt;
/// Khoảng [min, max] của mỗi cảm biến lấy từ số liệu 7 ngày gần nhất (giá trị kỹ thuật nếu có công thức đã duyệt, không thì số đo gốc).
/// </summary>
public static class DemoThresholdCli
{
    public const string Command = "nguong-mau";

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        if (args.Length < 2) { Console.Error.WriteLine($"Cách dùng: {Command} <MÃ DỰ ÁN GIẢ LẬP>"); return 2; }
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AitoDbContext>();
        var q = scope.ServiceProvider.GetRequiredService<DataSeriesQueries>();
        var to = DateTimeOffset.UtcNow; var from = to.AddDays(-7);
        try
        {
            var r = await DemoThresholdSeeder.ApplyAsync(db, scope.ServiceProvider.GetRequiredService<AccessService>(), args[1], async (projectId, m) =>
            {
                var s = await q.SummaryAsync(projectId, m.MeasurementId, m.Engineering, from, to, CancellationToken.None);
                return s.N > 0 && s.Min is { } lo && s.Max is { } hi ? (lo, hi) : null;
            }, CancellationToken.None);
            Console.WriteLine($"Đã cài {r.Created} ngưỡng mẫu, bỏ qua {r.Skipped} cảm biến. Theo mức: "
                + string.Join(", ", r.ByCategory.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}")));
            return 0;
        }
        catch (InvalidOperationException ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }
}
