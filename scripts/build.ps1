# Builds the Windows app into winui\publish.
# Requires the .NET 10 SDK (use-dotnet.ps1 finds it). NuGet packages are restored from nuget.org.
# Double-click build.cmd, or:
#   powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1

param([string]$Version = "", [switch]$StageOnly)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

. (Join-Path $PSScriptRoot "use-dotnet.ps1")

Write-Host "dotnet SDK:"
dotnet --version

$proj = Join-Path $root "winui\NoFilterGPT.Code.csproj"
$out = Join-Path $root "winui\publish"
$nuget = "https://api.nuget.org/v3/index.json"
# Build into a staging folder and swap it in only when everything succeeded, so a failed build never leaves you without an app.
$stage = Join-Path $root "winui\publish-staging"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }

$versionArg = if ($Version) { "-p:Version=$Version" } else { "-p:NoVersionOverride=1" }
dotnet restore $proj -r win-x64 --source $nuget
if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed ($LASTEXITCODE)" }

dotnet publish $proj -c Release -r win-x64 --self-contained true --source $nuget -p:Platform=x64 -p:WindowsPackageType=None -p:WindowsAppSDKSelfContained=true $versionArg -o $stage
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

foreach ($extra in @("config.example.json")) {
    $src = Join-Path $root $extra
    if (Test-Path $src) { Copy-Item $src (Join-Path $stage $extra) -Force }
}
# The engine that runs models on the user's own PC. The first build downloads it (about 30 MB).
$engine = Join-Path $root "third_party\engine"
try { & (Join-Path $PSScriptRoot "get-engine.ps1") } catch { Write-Warning $_.Exception.Message }
if (Test-Path (Join-Path $engine "llama-server.exe")) { Copy-Item $engine (Join-Path $stage "engine") -Recurse -Force }
else { Write-Warning "No engine in third_party\engine: this build cannot run models on the PC. Run scripts\get-engine.ps1." }
if (-not (Test-Path (Join-Path $stage "NoFilterGPT Code.exe"))) { throw "Publish did not produce NoFilterGPT Code.exe" }
if ($StageOnly) { Write-Host "Built into $stage"; return }

$running = Get-Process -Name "NoFilterGPT Code" -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($out + "\", [StringComparison]::OrdinalIgnoreCase) }
if ($running) { throw "The new build is ready in winui\publish-staging, but NoFilterGPT Code is still running from winui\publish. Close the app window, then run this script again (or use Update app inside the app)." }
for ($try = 1; $try -le 5; $try++) {
    try {
        if (Test-Path $out) { Remove-Item $out -Recurse -Force -ErrorAction Stop }
        Move-Item $stage $out -ErrorAction Stop
        break
    } catch {
        if ($try -eq 5) { throw "Could not replace winui\publish: $($_.Exception.Message)" }
        Start-Sleep -Seconds 1
    }
}

$app = Join-Path $out "NoFilterGPT Code.exe"
if (-not (Test-Path $app)) { throw "Publish did not produce $app" }

Write-Host ""
Write-Host "Ready: $app"
Write-Host "Double-click that exe."
