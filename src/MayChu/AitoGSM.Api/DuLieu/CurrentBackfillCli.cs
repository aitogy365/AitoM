using AitoGSM.Infrastructure.TimeSeries;

namespace AitoGSM.Api.Data;

/// <summary>
/// QM-11: lệnh quản trị nạp ngược bảng phụ engineering_current (giá trị kỹ thuật hiện hành) từ engineering_result – KHÔNG chạy tự động:
///   dotnet AitoGSM.Api.dll nap-nguoc-hien-hanh [YYYYMM]
/// Không đối số → mọi tháng (lần lượt từng tháng, ít RAM); có YYYYMM → chỉ tháng đó. Chạy lại an toàn. Chỉ đọc engineering_result (C1).
/// Nạp xong và đối chiếu không còn tháng THIẾU mới bật TimeSeries__LongRange__UseCurrentTable=true.
/// </summary>
public static class CurrentBackfillCli
{
    public const string Command = "nap-nguoc-hien-hanh";

    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        var month = args.Skip(1).FirstOrDefault();
        await using var scope = services.CreateAsyncScope();
        try
        {
            await scope.ServiceProvider.GetRequiredService<ClickHouseSchema>().EnsureAsync(CancellationToken.None); // bảo đảm có bảng phụ + MV trước khi nạp
            var n = await scope.ServiceProvider.GetRequiredService<EngineeringCurrentBackfill>().RunAsync(month, Console.WriteLine, CancellationToken.None);
            Console.WriteLine($"Đã nạp {n} tháng vào engineering_current.");
            return 0;
        }
        catch (ArgumentException ex) { Console.Error.WriteLine(ex.Message); return 2; }
        catch (ClickHouseException ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }
}
