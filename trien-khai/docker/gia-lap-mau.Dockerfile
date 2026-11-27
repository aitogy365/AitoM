# Dự án MẪU quảng cáo (chủ dự án duyệt 27/11/2026): một image chứa MÁY THU THẬP THẬT (aito-collector) + bộ giả lập 7 Huasi DCT20S (aito-gia-lap demo-thiet-bi).
# Hai dịch vụ compose dùng chung image này (xem compose.kiem-thu.yaml, profile "mau"). Số liệu đi đúng đường thật: DCT20S ảo → TCP → máy thu thập → HTTPS → API.
# Base image ghim digest như api.Dockerfile. Build từ thư mục gốc kho mã:
#   docker build -f trien-khai/docker/gia-lap-mau.Dockerfile -t aitomonitoring/gia-lap-mau:<commit> .

FROM mcr.microsoft.com/dotnet/sdk@sha256:bef136a371963aaa46ec97882845ef6f54dec15728bb4b128b1c2a400ffbc9b4 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props AitoMonitoring.slnx ./
COPY src/ src/
RUN dotnet publish src/Edge/AitoMonitoring.Collector/AitoMonitoring.Collector.csproj -c Release -o /app/collector /p:UseAppHost=false \
 && dotnet publish src/CongCu/AitoMonitoring.GiaLap/AitoMonitoring.GiaLap.csproj -c Release -o /app/gia-lap /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet@sha256:12b1135f5f8b3c0a214f2a680ff2033dff4f684f445d6c697d9524ceeb303586
WORKDIR /app
COPY --from=build /app ./
# Thư mục dữ liệu (khóa máy + bộ đệm máy thu thập, trạng thái bộ giả lập) – volume có tên nhận quyền sở hữu từ đây
RUN mkdir -p /data/collector /data/mau && chown -R $APP_UID /data
ENV Collector__TokenFile=/data/collector/token \
    Collector__SpoolPath=/data/collector/spool.db \
    Discovery__Enabled=false \
    DOTNET_gcServer=0
USER $APP_UID
# Mặc định chạy máy thu thập; dịch vụ thiết bị ảo đổi lệnh (compose)
ENTRYPOINT ["dotnet"]
CMD ["/app/collector/aito-collector.dll"]
