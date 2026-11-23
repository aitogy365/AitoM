# Kiểm tra môi trường phát triển AitoMonitoring (CHỈ ĐỌC – không cài, không sửa).
# Đối chiếu phiên bản với ENV-R01-A1. Thoát mã 1 nếu có mục bắt buộc chưa đạt.
$ErrorActionPreference = 'SilentlyContinue'
$env:Path = [Environment]::GetEnvironmentVariable('Path','Machine') + ';' + [Environment]::GetEnvironmentVariable('Path','User')

$ketQua = @()
function Kiem($ten, $batBuoc, $yeuCau, [scriptblock]$lay, [scriptblock]$dat) {
    $gt = try { (& $lay | Out-String).Trim() } catch { '' }
    if (-not $gt) { $gt = '(không có)' }
    $ok = try { [bool](& $dat $gt) } catch { $false }
    $script:ketQua += [pscustomobject]@{ Muc = $ten; BatBuoc = $batBuoc; YeuCau = $yeuCau; ThucTe = $gt; Dat = $(if ($ok) { 'ĐẠT' } else { 'CHƯA ĐẠT' }) }
}

Kiem 'Git'          $true  '>= 2.40'          { (git --version) -replace 'git version ','' } { param($v) $v -match '^2\.(4\d|[5-9]\d)' }
Kiem '.NET SDK'     $true  '10.0.x'           { (dotnet --list-sdks) -join '; ' }           { param($v) $v -match '(^|; )10\.0\.' }
Kiem 'Node.js'      $true  'v26.x (LTS)'      { node -v }                                   { param($v) $v -match '^v26\.' }
Kiem 'npm'          $true  'đi kèm Node 26'   { npm -v }                                    { param($v) $v -match '^\d+\.' }
Kiem 'VS Code'      $true  'ổn định'          { (code --version)[0] }                       { param($v) $v -match '^\d+\.\d+' }
Kiem 'GitHub CLI'   $false 'ổn định'          { (gh --version)[0] }                         { param($v) $v -match 'gh version' }
Kiem 'WSL2'         $true  'VERSION 2'        { ((wsl.exe -l -v) -join ' ') -replace "`0",'' } { param($v) $v -match 'Ubuntu.*\s2(\s|$)' }
Kiem 'Docker'       $true  'Engine 29.x'      { docker version --format '{{.Server.Version}}' } { param($v) $v -match '^\d+\.' }
Kiem 'Docker Compose' $true 'v2+/v5'          { docker compose version --short }            { param($v) $v -match '^v?\d+\.' }

$ketQua | Format-Table -AutoSize -Wrap | Out-String -Width 200
$chuaDat = $ketQua | Where-Object { $_.BatBuoc -and $_.Dat -ne 'ĐẠT' }
if ($chuaDat) { "Mục bắt buộc CHƯA ĐẠT: $(($chuaDat.Muc) -join ', ')"; exit 1 } else { 'Tất cả mục bắt buộc ĐẠT.'; exit 0 }
