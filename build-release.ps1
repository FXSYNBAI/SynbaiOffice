<#
.SYNOPSIS
    Construiește Synbai Office și generează pachetul portabil (zip).

.DESCRIPTION
    1. dotnet publish -c Release -r win-x64 (single-file, self-contained)
    2. Copiază executabilul și asseturile (dictionare, logo, stickers,
       SpeechToText.ps1) într-un folder de staging
    3. Arhivează conținutul în dist\SynbaiOffice-<version>-win-x64.zip
    4. Calculează și scrie SHA256 pentru arhivă

    Layout-ul zip-ului este identic cu cel din installerul Inno Setup
    (SynbaiOffice.iss): SynbaiOffice.exe + assets\...

.EXAMPLE
    .\build-release.ps1
    .\build-release.ps1 -Version 0.2.1
    .\build-release.ps1 -WithInstaller   # încearcă și build-ul .iss (necesită Inno Setup)
#>
param(
    [string]$Version = "0.2.1",
    [switch]$WithInstaller,
    [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root
$dotnetCommand = Get-Command dotnet.exe -ErrorAction SilentlyContinue
$dotnet = if ($dotnetCommand) { $dotnetCommand.Source } else { Join-Path $env:ProgramFiles "dotnet\dotnet.exe" }
if (-not (Test-Path -LiteralPath $dotnet -PathType Leaf)) { throw "The .NET 10 SDK was not found." }

# --- 0. Signing regression suite --------------------------------------------
Write-Host "==> Verificări de semnare PDF" -ForegroundColor Cyan
& $dotnet run --project "tests\SigningSelfTest\SigningSelfTest.csproj" -c Release
if ($LASTEXITCODE -ne 0) { throw "Verificările de semnare PDF au eșuat (cod $LASTEXITCODE)." }

# --- 1. Build & publish -----------------------------------------------------
if (-not $SkipBuild) {
    Write-Host "==> dotnet publish (Release, win-x64, single-file)" -ForegroundColor Cyan
    & $dotnet publish SynbaiOffice.csproj -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:Version=$Version -p:PublishDir="$root\publish\"
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish a eșuat (cod $LASTEXITCODE)." }
}

$published = Join-Path $root "publish\SynbaiOffice.exe"
if (-not (Test-Path $published)) { throw "Nu am găsit publish\SynbaiOffice.exe — rulează fără -SkipBuild." }

# --- 2. Staging --------------------------------------------------------------
$staging = Join-Path $root "build\staging"
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
New-Item -ItemType Directory -Path $staging | Out-Null

Write-Host "==> Se populează folderul de staging" -ForegroundColor Cyan
Copy-Item $published $staging
if (Test-Path "publish\SynbaiOffice.pdb") { Copy-Item "publish\SynbaiOffice.pdb" $staging }
foreach ($asset in @("dictionaries", "logo", "stickers")) {
    Copy-Item "assets\$asset" (Join-Path $staging "assets\$asset") -Recurse -Force
}
if (Test-Path "assets\SpeechToText.ps1") {
    New-Item -ItemType Directory -Path (Join-Path $staging "assets") -Force | Out-Null
    Copy-Item "assets\SpeechToText.ps1" (Join-Path $staging "assets\SpeechToText.ps1")
}

$dictCount = (Get-ChildItem (Join-Path $staging "assets\dictionaries") -Directory).Count
Write-Host "    Dicționare incluse: $dictCount"

# --- 3. Zip ------------------------------------------------------------------
$dist = Join-Path $root "dist"
New-Item -ItemType Directory -Path $dist -Force | Out-Null
$zip = Join-Path $dist "SynbaiOffice-$Version-win-x64.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }

Write-Host "==> Comprimare în $zip" -ForegroundColor Cyan
Compress-Archive -Path (Join-Path $staging "*") -DestinationPath $zip -CompressionLevel Optimal

# --- 4. Checksum --------------------------------------------------------------
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
Set-Content -Path "$zip.sha256" -Value $hash -Encoding ascii
Write-Host "    SHA256: $hash" -ForegroundColor Green
Write-Host "==> Gata: $zip" -ForegroundColor Green

# --- 5. Installer (opțional) --------------------------------------------------
if ($WithInstaller) {
    $iscc = @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    ) | Where-Object { Test-Path $_ } | Select-Object -First 1
    if ($iscc) {
        Write-Host "==> Inno Setup: $iscc" -ForegroundColor Cyan
        & $iscc "/DMyAppVersion=$Version" SynbaiOffice.iss
        if ($LASTEXITCODE -ne 0) { throw "ISCC a eșuat (cod $LASTEXITCODE)." }
    } else {
        Write-Host "    Inno Setup nu este instalat — săriu build-ul .iss." -ForegroundColor Yellow
    }
}
