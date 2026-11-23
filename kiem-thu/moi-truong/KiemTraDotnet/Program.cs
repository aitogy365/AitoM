// Kiểm thử MÔI TRƯỜNG (smoke test) – không phải mã nghiệp vụ AitoMonitoring.
// Mục đích: xác nhận .NET 10 SDK biên dịch và chạy được ứng dụng ASP.NET Core trên máy phát triển.
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/suc-khoe", () => Results.Ok(new
{
    trangThai = "OK",
    dotnet = Environment.Version.ToString(),
    heDieuHanh = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
    thoiDiemUtc = DateTime.UtcNow
}));

app.Run();
