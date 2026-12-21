# AitoGSM API – image cho môi trường KIỂM THỬ (PDP §30.13 Docker Compose).
# Base image ghim digest (kiểm tra 23/11/2026): SDK 10.0.404 (khớp global.json), ASP.NET Core runtime 10.0.15,
# Node 26.13.1 (khớp máy phát triển) chỉ dùng để build giao diện – không có trong image chạy.
# Build từ thư mục gốc kho mã: docker build -f trien-khai/docker/api.Dockerfile -t aitomonitoring/api:<commit> .

# Giao diện React/TypeScript (REQ-ARC-008) – build tĩnh, API phục vụ cùng tên miền.
FROM node@sha256:6bd9ab43c0ec0190ca7b2d193906cb8b7edf6e7f4afa43ddeccd6452710bffb5 AS web
WORKDIR /web
COPY src/GiaoDien/AitoGSM.Web/package.json src/GiaoDien/AitoGSM.Web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY src/GiaoDien/AitoGSM.Web/ ./
RUN npm run build
# WEB-01 (AITOGY-GSM-WEB-R01): trang giới thiệu tĩnh – HTML thuần, không thư viện ngoài (logo lấy từ public/ của giao diện).
# Chép ĐÚNG bố cục kho dưới /trang (test đọc tài liệu yêu cầu ở tai-lieu/ và index.html của SPA – lỗi build 20/12/2026 khi thiếu).
WORKDIR /trang
COPY src/TrangGioiThieu/ /trang/src/TrangGioiThieu/
COPY src/GiaoDien/AitoGSM.Web/public/ /trang/src/GiaoDien/AitoGSM.Web/public/
COPY src/GiaoDien/AitoGSM.Web/index.html /trang/src/GiaoDien/AitoGSM.Web/index.html
# 21/12/2026: chep MOI tai lieu .md cua website (build c5fc166 hong vi thieu SUA-GIAO-DIEN-2112.md ma test doc).
COPY tai-lieu/website/*.md /trang/tai-lieu/website/
RUN cd /trang/src/TrangGioiThieu && node --test "kiem-thu/*.test.mjs" && node xay-dung.mjs /trang/dist

FROM mcr.microsoft.com/dotnet/sdk@sha256:bef136a371963aaa46ec97882845ef6f54dec15728bb4b128b1c2a400ffbc9b4 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props AitoGSM.slnx ./
COPY src/ src/
COPY co-so-du-lieu/ co-so-du-lieu/
RUN dotnet restore src/MayChu/AitoGSM.Api/AitoGSM.Api.csproj
RUN dotnet publish src/MayChu/AitoGSM.Api/AitoGSM.Api.csproj -c Release -o /app --no-restore /p:UseAppHost=false
# Máy thu thập Windows – MỘT tệp aito-collector.exe tự chứa (29/11/2026): tải ở website (/tai-ve/aito-collector.exe), mở lên bấm Yes
# là tự cài dịch vụ, tự chạy lại sau mất điện. Phát hành cùng mỗi lần triển khai → máy thu thập mới luôn nhận bản khớp máy chủ.
RUN dotnet publish src/Edge/AitoGSM.Collector/AitoGSM.Collector.csproj -c Release -r win-x64 --self-contained     -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o /collector

FROM mcr.microsoft.com/dotnet/aspnet@sha256:12b1135f5f8b3c0a214f2a680ff2033dff4f684f445d6c697d9524ceeb303586
WORKDIR /app
COPY --from=build /app ./
# WEB-01: gốc «/» = trang giới thiệu tĩnh; SPA quan trắc ở /app/ (vite base /app/).
COPY --from=web /trang/dist ./wwwroot
COPY --from=web /web/dist ./wwwroot/app
COPY --from=build /collector/aito-collector.exe ./wwwroot/tai-ve/aito-collector.exe
# A1 (R04): mã commit gắn vào image → /health và Cài đặt › Hệ thống hiện bản đang chạy.
# Build: docker build --build-arg AITO_COMMIT=$(git rev-parse --short HEAD) …
ARG AITO_COMMIT=unknown
ENV AITO_COMMIT=$AITO_COMMIT
ENV ASPNETCORE_URLS=http://0.0.0.0:8080 \
    DOTNET_gcServer=0
# Chạy bằng người dùng không phải root có sẵn trong image chính thức.
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "AitoGSM.Api.dll"]
