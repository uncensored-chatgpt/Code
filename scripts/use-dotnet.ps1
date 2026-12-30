# Finds the newest .NET 10 SDK on this PC and makes "dotnet" mean that one for the rest of the script (newer = newer security
# fixes in the app, which carries .NET inside). Dot-source it: . .\scripts\use-dotnet.ps1
$sdkHomes = @()
$onPath = Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
if ($onPath) { $sdkHomes += Split-Path -Parent $onPath.Source }
$sdkHomes += (Join-Path $env:ProgramFiles "dotnet"), (Join-Path $env:LOCALAPPDATA "Microsoft\dotnet"), (Join-Path $env:USERPROFILE ".dotnet"), (Join-Path $env:USERPROFILE "dotnet10\sdk")
$sdkHome = $null; $sdkNewest = [version]"0.0"
foreach ($sdkTry in $sdkHomes) {
    if (-not (Test-Path (Join-Path $sdkTry "dotnet.exe"))) { continue }
    foreach ($sdkDir in Get-ChildItem (Join-Path $sdkTry "sdk") -Directory -Filter "10.*" -ErrorAction SilentlyContinue) {
        if ($sdkDir.Name -match '^\d+\.\d+\.\d+$' -and [version]$sdkDir.Name -gt $sdkNewest) { $sdkNewest = [version]$sdkDir.Name; $sdkHome = $sdkTry }
    }
}
if (-not $sdkHome) { throw "The .NET 10 SDK was not found. Install it from https://dotnet.microsoft.com/download/dotnet/10.0, then open a new terminal." }
$env:DOTNET_ROOT = $sdkHome
if (($env:PATH -split ";")[0] -ne $sdkHome) { $env:PATH = "$sdkHome;$env:PATH" }
