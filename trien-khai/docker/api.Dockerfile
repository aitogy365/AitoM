# AitoMonitoring API – image cho môi trường KIỂM THỬ (PDP §30.13 Docker Compose).
# Base image ghim digest (kiểm tra 23/11/2026): SDK 10.0.404 (khớp global.json), ASP.NET Core runtime 10.0.15,
# Node 26.13.1 (khớp máy phát triển) chỉ dùng để build giao diện – không có trong image chạy.
# Build từ thư mục gốc kho mã: docker build -f trien-khai/docker/api.Dockerfile -t aitomonitoring/api:<commit> .

# Giao diện React/TypeScript (REQ-ARC-008) – build tĩnh, API phục vụ cùng tên miền.
FROM node@sha256:6bd9ab43c0ec0190ca7b2d193906cb8b7edf6e7f4afa43ddeccd6452710bffb5 AS web
WORKDIR /web
COPY src/GiaoDien/AitoMonitoring.Web/package.json src/GiaoDien/AitoMonitoring.Web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY src/GiaoDien/AitoMonitoring.Web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk@sha256:bef136a371963aaa46ec97882845ef6f54dec15728bb4b128b1c2a400ffbc9b4 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props AitoMonitoring.slnx ./
COPY src/ src/
COPY co-so-du-lieu/ co-so-du-lieu/
RUN dotnet restore src/MayChu/AitoMonitoring.Api/AitoMonitoring.Api.csproj
RUN dotnet publish src/MayChu/AitoMonitoring.Api/AitoMonitoring.Api.csproj -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet@sha256:12b1135f5f8b3c0a214f2a680ff2033dff4f684f445d6c697d9524ceeb303586
WORKDIR /app
COPY --from=build /app ./
COPY --from=web /web/dist ./wwwroot
ENV ASPNETCORE_URLS=http://0.0.0.0:8080 \
    DOTNET_gcServer=0
# Chạy bằng người dùng không phải root có sẵn trong image chính thức.
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "AitoMonitoring.Api.dll"]
