# AitoMonitoring – kéo bản sao lưu PostgreSQL từ VPS kiểm thử về máy phát triển (QĐ-ENV-R02, OI-26).
# Chỉ ĐỌC trên VPS (không cần sudo). Không chứa bí mật: dùng khóa SSH có sẵn trong %USERPROFILE%\.ssh.
# Chạy tay:   powershell -NoProfile -ExecutionPolicy Bypass -File cong-cu\keo-sao-luu-vps.ps1
# Lịch:       Task Scheduler "AitoMonitoring - Keo sao luu VPS" (hằng ngày 09:00, chạy bù nếu máy tắt).
param(
    [string]$MayChu   = 'aitodeploy@157.10.200.233',
    [string]$Khoa     = "$env:USERPROFILE\.ssh\aitomonitoring_vps",
    [string]$ThuMucVps = '/var/backups/aitomonitoring/pg',
    [string]$ThuMucMay = 'E:\AitoMonitoring_SaoLuu\pg',
    [string]$ThuMucVpsCh = '/var/backups/aitomonitoring/ch',
    [string]$ThuMucMayCh = 'E:\AitoMonitoring_SaoLuu\ch',
    [int]$GiuNgay     = 30
)
$ErrorActionPreference = 'Stop'
$ssh = "$env:WINDIR\System32\OpenSSH\ssh.exe"; $scp = "$env:WINDIR\System32\OpenSSH\scp.exe"
New-Item -ItemType Directory -Force -Path $ThuMucMay | Out-Null
$nhatKy = Join-Path $ThuMucMay 'nhat-ky-keo.txt'
function Ghi($s) { $d = "$(Get-Date -Format s) $s"; Add-Content -Path $nhatKy -Value $d -Encoding UTF8; Write-Output $d }

try {
    $dsVps = & $ssh -i $Khoa -o BatchMode=yes -o ConnectTimeout=15 $MayChu "ls -1 $ThuMucVps/ | grep -E '^aitomonitoring-.*\.dump(\.sha256)?$'"
    if ($LASTEXITCODE -ne 0) { throw "Không liệt kê được thư mục sao lưu trên VPS (mã $LASTEXITCODE)" }
    $moi = 0; $loi = 0
    foreach ($ten in ($dsVps | Where-Object { $_ -like '*.dump' })) {
        $dich = Join-Path $ThuMucMay $ten
        if (Test-Path $dich) { continue }
        & $scp -q -i $Khoa -o BatchMode=yes "${MayChu}:$ThuMucVps/$ten" "$dich.tmp"
        & $scp -q -i $Khoa -o BatchMode=yes "${MayChu}:$ThuMucVps/$ten.sha256" "$dich.sha256"
        $mongDoi = ((Get-Content "$dich.sha256" -Raw).Trim() -split '\s+')[0].ToLower()
        $thucTe  = (Get-FileHash "$dich.tmp" -Algorithm SHA256).Hash.ToLower()
        if ($mongDoi -eq $thucTe) { Move-Item "$dich.tmp" $dich; $moi++; Ghi "OK  $ten ($((Get-Item $dich).Length) byte, SHA-256 khớp)" }
        else { Remove-Item "$dich.tmp","$dich.sha256" -Force; $loi++; Ghi "LỖI $ten – SHA-256 không khớp, đã bỏ" }
    }
    $cu = Get-ChildItem $ThuMucMay -Filter 'aitomonitoring-*.dump*' | Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-$GiuNgay) }
    $cu | Remove-Item -Force
    Ghi "Xong: mới $moi, lỗi $loi, xóa quá $GiuNgay ngày $(@($cu).Count). Tổng bản trên máy: $(@(Get-ChildItem $ThuMucMay -Filter 'aitomonitoring-*.dump').Count)"
    # ClickHouse (G5-C): đồng bộ tệp tháng + bảng kê theo SHA-256 (tệp tháng chỉ tải lại khi đổi)
    $dsCh = & $ssh -i $Khoa -o BatchMode=yes -o ConnectTimeout=15 $MayChu "cd $ThuMucVpsCh 2>/dev/null && find . -type f \( -name '*.native.gz' -o -name 'manifest-*.tsv' -o -name 'schema.sql' \) -exec sha256sum {} +"
    if ($LASTEXITCODE -eq 0) {
        $chMoi = 0
        foreach ($dong in $dsCh) {
            $parts = $dong -split '\s+', 2; $sha = $parts[0]; $rel = $parts[1].TrimStart('.', '/')
            $dich = Join-Path $ThuMucMayCh ($rel.Replace('/', [IO.Path]::DirectorySeparatorChar))
            if ((Test-Path $dich) -and ((Get-FileHash $dich -Algorithm SHA256).Hash.ToLower() -eq $sha)) { continue }
            New-Item -ItemType Directory -Force -Path (Split-Path $dich) | Out-Null
            & $scp -q -i $Khoa -o BatchMode=yes "${MayChu}:$ThuMucVpsCh/$rel" "$dich.tmp"
            if ((Get-FileHash "$dich.tmp" -Algorithm SHA256).Hash.ToLower() -eq $sha) { Move-Item -Force "$dich.tmp" $dich; $chMoi++ }
            else { Remove-Item "$dich.tmp" -Force; $loi++; Ghi "LỖI CH $rel – SHA-256 không khớp" }
        }
        Ghi "ClickHouse: tải mới/đổi $chMoi tệp"
    } else { Ghi "ClickHouse: chưa có sao lưu trên VPS (bỏ qua)" }
    if ($loi -gt 0) { exit 2 }
} catch {
    Ghi "LỖI: $($_.Exception.Message)"; exit 1
}
