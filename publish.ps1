# Đóng gói app thành bản portable self-contained:
#   - Máy đích KHÔNG cần cài .NET
#   - Kèm theo tools\ (yt-dlp, ffmpeg)
#   - Gom vào 1 file exe duy nhất
#
# Cách dùng (PowerShell, chạy tại thư mục project):
#   .\publish.ps1
#
# Kết quả: thư mục .\publish\ chứa MangaDownloader.exe + tools\
# Chỉ cần zip thư mục publish rồi copy sang máy khác hoặc USB.

param(
    [string]$Runtime = "win-x64",
    [string]$Output = "publish",
    [bool]$EmbedTools = $true
)

$ErrorActionPreference = "Stop"

Write-Host "Publishing MangaDownloader ($Runtime, self-contained)..." -ForegroundColor Cyan

dotnet publish MangaDownloader.csproj `
    -c Release `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:EmbedTools=$EmbedTools `
    -o $Output

if ($LASTEXITCODE -ne 0) {
    Write-Host "Publish thất bại." -ForegroundColor Red
    exit $LASTEXITCODE
}

# Đảm bảo tools\ (yt-dlp, ffmpeg) có mặt trong bản publish.
# Khi nhúng tools vào exe (EmbedTools=true) thì không cần thư mục ngoài.
if ($EmbedTools -eq $false) {
    $toolsSource = Join-Path $PSScriptRoot "tools"
    if (Test-Path $toolsSource) {
        $toolsTarget = Join-Path $Output "tools"
        New-Item -ItemType Directory -Force $toolsTarget | Out-Null
        Copy-Item (Join-Path $toolsSource "*") $toolsTarget -Recurse -Force
    }
}

$exe = Join-Path $Output "MangaDownloader.exe"
$sizeMb = [Math]::Round((Get-Item $exe).Length / 1MB)

Write-Host ""
Write-Host "Xong! $exe ($sizeMb MB)" -ForegroundColor Green
Write-Host "Thư mục '$Output' có thể zip/copy sang máy khác hoặc USB."

if ($EmbedTools) {
    Write-Host "Tools (yt-dlp, ffmpeg) đã nhúng trong exe - chỉ cần gửi đúng file .exe."
} else {
    Write-Host "Lưu ý: cần cả thư mục tools\ nếu muốn dùng tính năng tải video."
}
