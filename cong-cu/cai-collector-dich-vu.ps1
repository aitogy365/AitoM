# Cài (hoặc cập nhật) aito-collector thành DỊCH VỤ WINDOWS trên máy thu thập.
# Sau khi cài: mất điện / tắt máy / đăng xuất rồi bật lại → collector tự chạy khi Windows khởi động, không cần đăng nhập.
# Cách dùng (tự xin quyền quản trị):  powershell -ExecutionPolicy Bypass -File cong-cu\cai-collector-dich-vu.ps1
# Không đụng khóa máy và kho đệm tại C:\ProgramData\AitoCollector (máy giữ nguyên dự án đã gán, số liệu chưa gửi vẫn còn).
param([string]$ThuMuc = (Join-Path $env:ProgramFiles 'AitoCollector'))
$ErrorActionPreference = 'Stop'

$laQuanTri = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $laQuanTri) {
    Write-Host 'Cần quyền quản trị – đang mở lại script với quyền quản trị (bấm Yes ở hộp thoại UAC)...'
    Start-Process powershell.exe -Verb RunAs -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-NoExit', '-File', "`"$PSCommandPath`"", '-ThuMuc', "`"$ThuMuc`"")
    exit 0
}

$repo = Split-Path -Parent $PSScriptRoot
$duAn = Join-Path $repo 'src\Edge\AitoMonitoring.Collector\AitoMonitoring.Collector.csproj'

# 1. Dừng collector đang chạy (dịch vụ cũ, hoặc bản chạy tay 'dotnet run' / exe) để không tranh cổng COM và tệp kho đệm
if (Get-Service aito-collector -ErrorAction SilentlyContinue) { Stop-Service aito-collector -Force -ErrorAction SilentlyContinue }
Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'aito-collector.exe' -or ($_.Name -eq 'dotnet.exe' -and $_.CommandLine -match 'AitoMonitoring\.Collector') } |
    ForEach-Object { Write-Host "Dừng tiến trình collector chạy tay (PID $($_.ProcessId))"; Stop-Process -Id $_.ProcessId -Force }
Start-Sleep -Seconds 2

# 2. Publish bản tự chứa (không cần cài .NET) vào thư mục cố định
Write-Host "Đang publish collector vào $ThuMuc ..."
dotnet publish $duAn -c Release -r win-x64 --self-contained -o $ThuMuc --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Publish lỗi' }

# 3. Cài dịch vụ (tự động khởi động cùng Windows, tự khởi động lại khi lỗi)
& (Join-Path $ThuMuc 'aito-collector.exe') cai-dich-vu
if ($LASTEXITCODE -ne 0) { throw "Cài dịch vụ lỗi (mã $LASTEXITCODE)" }

Start-Sleep -Seconds 5
Get-Service aito-collector | Format-List Name, Status, StartType
sc.exe qfailure aito-collector
Write-Host 'XONG. Nhật ký dịch vụ: Event Viewer › Windows Logs › Application, nguồn "aito-collector".'
