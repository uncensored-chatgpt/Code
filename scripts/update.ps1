# Rebuilds NoFilterGPT Code from this folder and starts the new build.
# The "Update app" button in the app runs this; you can also run it yourself:
#   powershell -ExecutionPolicy Bypass -File .\scripts\update.ps1
param([int]$AppPid = 0)

$root = Split-Path -Parent $PSScriptRoot
$publish = Join-Path $root "winui\publish"
$exe = Join-Path $publish "NoFilterGPT Code.exe"
$Host.UI.RawUI.WindowTitle = "Updating NoFilterGPT Code"
Write-Host "Updating NoFilterGPT Code..." -ForegroundColor Magenta

# Wait for the app that started this to close, then make sure no copy is still holding the files.
if ($AppPid -gt 0) {
    try { Wait-Process -Id $AppPid -Timeout 15 -ErrorAction Stop } catch { }
}
Get-Process -Name "NoFilterGPT Code" -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and $_.Path.StartsWith($publish + "\", [StringComparison]::OrdinalIgnoreCase) } |
    ForEach-Object { try { $_ | Stop-Process -Force } catch { } }
Start-Sleep -Milliseconds 800

$ok = $true
try {
    & (Join-Path $PSScriptRoot "build.ps1")
} catch {
    $ok = $false
    Write-Host ""
    Write-Host "The build failed, so the app was not changed:" -ForegroundColor Red
    Write-Host $_.Exception.Message -ForegroundColor Red
}

if (Test-Path $exe) { Start-Process -FilePath $exe }
if ($ok) {
    Write-Host ""
    Write-Host "Updated. The new build is starting." -ForegroundColor Green
    Start-Sleep -Seconds 2
} else {
    Write-Host "Your previous build was started again." -ForegroundColor Yellow
    Read-Host "Press Enter to close this window"
}
