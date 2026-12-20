# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Quy định cho phiên phát triển AI (Claude) – AitoGSM

Áp dụng theo R04 (AITOGY-GSM-KT-R04, mục 3) và R02 mục A4. Chủ dự án: Dương Văn Tuấn. Trả lời / báo cáo **bằng tiếng Việt** (chủ dự án không đọc tiếng Anh).

- Phiên AI **chỉ PREPARE / CHECK**: soạn mã, viết test, mở PR. **Không tự merge, không tự triển khai** lên VPS (test hoặc chính thức) – trừ khi chủ dự án cho phép rõ ràng từng lần.
- Mỗi mục làm trên **một nhánh và một PR** (đặt tên theo mã mục, vd. `fix/B1-ack-due`); chủ dự án có thể yêu cầu gộp nhiều mục vào một PR tổng hợp – khi đó mỗi mục một commit. Mô tả PR ghi mã mục và tiêu chí nghiệm thu.
- Viết test hỏng trước, sửa mã sau. PR thiếu test cho tiêu chí nghiệm thu không được duyệt.
- Làm theo thứ tự Đợt 0 → Đợt 1 → Đợt 2 của R04.
- Mục chuyên môn đo đạc / địa kỹ thuật (TT1–TT4, B1, B2, E1) phải kèm bộ dữ liệu kiểm thử và có kỹ sư chuyên ngành xác nhận.
- Không phá tài khoản gateway M100-DFCA9D8C và topic MQTT đang chạy thật (khóa chạy thử DEMO6 15–22/12/2026 đã được chủ dự án kết thúc sớm ngày 19/12).
- Không xóa số liệu đo gốc (C1). Không đưa bí mật vào kho (mẫu cấu hình dùng `*.env.mau`).

## Lệnh thường dùng

Máy chủ (.NET 10, solution `AitoGSM.slnx`; cảnh báo = lỗi ở cấu hình Release):

```bash
dotnet build AitoGSM.slnx -c Release
dotnet test kiem-thu/AitoGSM.UnitTests                                   # test đơn vị
dotnet test kiem-thu/AitoGSM.UnitTests --filter "FullyQualifiedName~AlarmHandling"   # một lớp / một ca
dotnet test kiem-thu/AitoGSM.IntegrationTests                             # cần AITO_TEST_PG (+ AITO_TEST_CH cho [ClickHouseFact]); thiếu biến → tự Skip
```

- Test tích hợp chạy với PostgreSQL/PostGIS và ClickHouse **thật** (`PostgresFixture` tạo CSDL riêng cho mỗi lớp test). Máy phát triển thường không có Docker → test tích hợp chỉ thật sự chạy trên CI.
- Ca test cần duyệt hai người (quy tắc tách nhiệm vụ chỉ bật khi ≥ 2 quản trị): `fx.Seed.Admin2` **không** có sẵn trong CSDL – bật bằng `SetAdmin2(true)` rồi `finally SetAdmin2(false)` (mẫu trong `SetupApiTests`, `ReportApiTests`).
- Migration (EF Core, đặt tên `MA_MUC_00N_TenTiengViet`, vd. `GD2_001_XuLyCanhBao`):
  ```bash
  cd src/MayChu
  dotnet ef migrations add <Ten> -p AitoGSM.Infrastructure -s AitoGSM.Api -o Persistence/Migrations
  dotnet ef migrations script <TuMigration> <DenMigration> --idempotent -p AitoGSM.Infrastructure -s AitoGSM.Api -o <tệp.sql>
  ```
  CI chặn nếu mô hình có thay đổi chưa sinh migration. Schema `alm`, `geo` và `ana` **không** có quyền mặc định cho vai trò `aito_app` → bảng mới ở các schema này phải có `GRANT … TO aito_app` trong migration (khối `DO $$ … IF EXISTS (… rolname = 'aito_app')`; test `SchemaGrantTests` kiểm `alm`/`geo`). Khi nhiều nhánh làm song song, chỉ sinh migration một lần sau khi gộp (snapshot mô hình xung đột).

Giao diện (`src/GiaoDien/AitoGSM.Web`, React + TypeScript + Vite):

```bash
npm ci
npm run build          # build-kb (bộ tri thức Trợ lý) → kiem-chuyen-ngu → tsc -b → vite build
npm test               # Vitest; một tệp: npx vitest run src/canhbao.test.ts
npx tsc -b             # kiểm kiểu nhanh
```

CI (`.github/workflows/kiem-thu.yml`) chỉ chạy khi **push lên main** hoặc **PR vào main** (nhánh tính năng phải mở PR nháp mới có CI). Ba job: `dotnet` (build + kiểm migration + test với service PostGIS/ClickHouse + quét lỗ hổng), `web` (build + Vitest + ngân sách dung lượng JS + `npm audit`), `kich-ban` (cú pháp + kiểm thử Mosquitto).

## Kiến trúc

**Máy chủ** – `src/MayChu`:
- `AitoGSM.Domain`: logic thuần, không phụ thuộc hạ tầng (ngưỡng cảnh báo `Alarms/ThresholdEngine`, công thức hiệu chuẩn `Engineering`, Dam Safe, gateway USR-M100, bộ bản vẽ…). Ưu tiên đặt logic mới ở đây để test đơn vị được.
- `AitoGSM.Infrastructure`: EF Core (`Persistence/AitoDbContext.cs`, quy ước snake_case, nhiều schema: `core`, `alm`, `geo`, `ingest`, `ops`…), ClickHouse (`TimeSeries`: `raw_reading`, `engineering_result`), MQTT (`Gateway/MqttGatewayBridge`, `UsrM100Poller`), các tiến trình nền.
- `AitoGSM.Api`: ASP.NET Core minimal API; mỗi thư mục tiếng Việt là một nhóm endpoint `Map*Endpoints` đăng ký trong `Program.cs`. Quyền đọc/ghi qua `http.ScopeAsync()` (`IsAitogy`, `CanRead(projectId)`, `ViewerProjects`); ghi nhật ký bằng `AccessService.Audit(...)` rồi `SaveChangesAsync`.
- Một image chạy nhiều vai trò theo đối số dòng lệnh trong `Program.cs`: API web (mặc định), `thu-nhan` (tiến trình thu nhận: cầu MQTT, bộ hỏi M100, đánh giá cảnh báo, tính kỹ thuật), `geoconvert-worker`, `damsafe-worker`, các lệnh quản trị. Chế độ tách thu nhận: `Acquisition:Mode` = `InProcess` | `Api` | `Worker` (`Infrastructure/DependencyInjection.cs`).
- Luồng số liệu: thiết bị (MQTT/HTTP/máy thu thập) → `raw_reading` (ClickHouse) → tính kỹ thuật (`engineering_result`) → `AlarmService` (hồ sơ `alm.episode`, chuyển cấp, thông báo) → API / luồng sự kiện SSE cho giao diện.

**Thiết bị biên** – `src/Edge` (máy thu thập Windows tại công trường, RS-485/LAN), `src/DungChung/AitoGSM.Contracts` (hợp đồng tiếp nhận dùng chung), `src/CongCu/AitoGSM.GiaLap` (giả lập thiết bị).

**Giao diện** – `src/GiaoDien/AitoGSM.Web/src`:
- `App.tsx`: khung (menu trái theo `menus.ts`, ô chọn dự án dùng chung, Tìm nhanh Ctrl+K, chuông, định tuyến hash `#/menu/the-con`). Dự án đang chọn dùng chung qua `nav.ts` (`useSharedProject`, sự kiện `aito-project`); đường dẫn cũ chuyển tiếp qua `LEGACY` trong `menus.ts`.
- `api.ts`: kiểu dữ liệu + lời gọi API. Thành phần dùng chung: `ui.tsx` (Modal, SortTh, NumField), `actions.tsx` (`notify` kèm Hoàn tác, `askConfirm`/`askText` thay cho confirm/prompt, xóa vào Thùng rác), `icons.tsx` (Lucide nét 1,75 – **nhập từng biểu tượng** vào `ICON_SET`, không `import *`), `so.ts` (`soDo(giá trị, đơn vị)` – độ phân giải theo đơn vị, không dùng 3 số lẻ cố định).
- Chuyển ngữ: mọi chữ tiếng Việt hiển thị trong `.tsx` phải qua `tx('…')`/`msg('…')` và có bản dịch trong `src/lang/en.ts` (khóa được kiểm kiểu – thiếu bản dịch thì `tsc` báo lỗi). Một số trang có từ điển vi/en riêng (danh sách `CO_TU_DIEN_RIENG` trong `scripts/kiem-chuyen-ngu.mjs`). Dữ liệu không hiển thị chứa chữ Việt: thêm chú thích `i18n-bo-qua` trên dòng.
- Đầu trang dùng chung (`khungui.tsx`): khung vẽ đường dẫn «Nhóm › Dự án» + tiêu đề; trang đặt nút lệnh bên phải bằng `<PageActions>…</PageActions>`, đổi tiêu đề bằng `<PageTitle title=… />`; nhãn trạng thái kèm biểu tượng bằng `<TrangThai status level>` (không chỉ dùng màu). Nút phẳng theo hồ sơ v3: `primary` = lệnh chính (mỗi vùng tối đa một), mặc định = lệnh phụ, `link`, `danger` (Xóa… luôn hỏi lại).
- Bộ tri thức Trợ lý `kb/*.json` + `scripts/extract-ui.mjs` (tự trích nhãn giao diện theo bảng tệp → màn hình). Đổi menu / đường dẫn màn hình / thêm trang phải sửa cả hai, nếu không `build-kb` trong CI báo lỗi. `kb/90-giao-dien.json` và `public/assist-kb.json` là tệp **sinh ra** khi build – xung đột khi gộp thì lấy một bên rồi `npm run build` lại.
- Logic thuần tách ra tệp `.ts` có test cùng tên (`canhbao.ts`, `bang.ts`, `nguong.ts`, `toado.ts`, `kyhieu.tsx`…).

**Triển khai** – `trien-khai/`: Docker Compose (`compose/compose.kiem-thu.yaml`, `compose.chinh-thuc.yaml`), Mosquitto (dynamic-security, `log_dest topic`), Nginx, sao lưu. Tập lệnh vận hành VPS ở `trien-khai/van-hanh/` (cài vào `/opt/aitomonitoring/van-hanh/`): `sao-luu-truoc-trien-khai.sh <commit>`, `doi-tag.sh <commit> [--thu-nhan]` (chỉ cho triển khai commit có CI `dotnet` + `web` xanh; `--thu-nhan` khi phần thu nhận/cảnh báo thay đổi). Migration trên VPS áp bằng script idempotent. Môi trường: kiểm thử `monitoring.aitogy.vn` (thư mục `/opt/aitomonitoring/kiem-thu`).

Hồ sơ duyệt giao diện (PDF: «ảnh sạch» mockup + «ảnh đánh số» + bảng «từng cú click») là chuẩn cho bố cục, nhãn, biểu tượng, màu – **phải mở xem ảnh mockup**, không chỉ đọc phần chữ (logo từng bị sót vì chỉ có trong ảnh). Khung «Lệnh trên màn hình này» trong mockup là chú thích của hồ sơ, không phải phần giao diện. Tài liệu yêu cầu đã duyệt nằm ở `tai-lieu/` (vd. `tai-lieu/giao-dien-v3/KE-HOACH.md`); quy ước đặt tên thư mục/mã theo tiếng Việt không dấu.
