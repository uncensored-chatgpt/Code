# Gets the engine that runs models on the user's own PC: llama.cpp's official Windows build (MIT license, about 30 MB).
# It works with NVIDIA, AMD and Intel graphics, and without a graphics card. Every build of the app ships it in "engine".
#   powershell -ExecutionPolicy Bypass -File .\scripts\get-engine.ps1
# The version and its checksum are fixed here on purpose; to move to a newer one, change both.
$ErrorActionPreference = "Stop"
$tag = "b13417"
$sha = "78a22d3fa72204bdba05a22a4c9a7ed9f9a2d53d6d8b4cfa5a17d5c940553d12"
$root = Split-Path -Parent $PSScriptRoot
$dir = Join-Path $root "third_party\engine"
$mark = Join-Path $dir "version.txt"
if ((Test-Path (Join-Path $dir "vcruntime140_1.dll")) -and (Test-Path $mark) -and (Get-Content $mark -Raw).Trim() -eq $tag) { Write-Host "Engine $tag is already here."; return }

$name = "llama-$tag-bin-win-vulkan-x64.zip"
$tmp = Join-Path ([IO.Path]::GetTempPath()) ("engine-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force $tmp | Out-Null
try {
    $zip = Join-Path $tmp $name
    $ProgressPreference = "SilentlyContinue"
    # Some connections cut long downloads off. Each new try goes on where the last one stopped.
    foreach ($try in 1..8) {
        & "$env:WINDIR\System32\curl.exe" -fsSL --connect-timeout 20 -C - -o $zip "https://github.com/ggml-org/llama.cpp/releases/download/$tag/$name"
        if ($LASTEXITCODE -eq 0) { break }
        if ($try -eq 8) { throw "The engine could not be downloaded. Check the internet connection, then run this again." }
        Write-Host "The download stopped. Going on..."; Start-Sleep 2
    }
    if ((Get-FileHash $zip -Algorithm SHA256).Hash -ne $sha) { throw "The download does not match its checksum. Nothing was installed." }
    Expand-Archive $zip (Join-Path $tmp "x")
    $server = Get-ChildItem (Join-Path $tmp "x") -Recurse -Filter "llama-server.exe" | Select-Object -First 1
    if (-not $server) { throw "llama-server.exe is not in $name" }
    if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
    New-Item -ItemType Directory -Force $dir | Out-Null
    # The server, the libraries it loads and the licenses. The other command line programs are not needed.
    Get-ChildItem $server.DirectoryName -File | Where-Object { $_.Name -eq "llama-server.exe" -or $_.Extension -eq ".dll" -or $_.Name -match "LICENSE" } | Copy-Item -Destination $dir
    # Microsoft's C++ runtime. Many PCs have it, not all; next to the engine it is always found. Only files signed by Microsoft are taken.
    foreach ($dll in @("msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll")) {
        $from = Join-Path $env:WINDIR "System32\$dll"
        if (-not (Test-Path $from)) { throw "$dll is missing on this PC. Install the Visual C++ Redistributable (x64), then run this again." }
        $sig = Get-AuthenticodeSignature $from
        if ($sig.Status -ne "Valid" -or $sig.SignerCertificate.Subject -notmatch "O=Microsoft Corporation") { throw "$from is not signed by Microsoft." }
        Copy-Item $from $dir
    }
    Set-Content $mark $tag -Encoding ascii
} finally { Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue }
& (Join-Path $dir "llama-server.exe") --version
if ($LASTEXITCODE -ne 0) { throw "The engine does not start." }
Write-Host "Engine $tag is in third_party\engine"
