param(
    [ValidatePattern("^\d+\.\d+\.\d+\.\d+$")]
    [string]$Version = "0.2.1.0",
    [string]$IdentityName = "PLOESTEANUDANVICTORPFA.SynbaiOffice"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$distRoot = Join-Path $root "dist\msix"
$packageRoot = Join-Path $distRoot "package"
$verifyRoot = Join-Path $distRoot "verify"
$staging = Join-Path $root "build\staging"
$manifestTemplate = Join-Path $root "store\Package.appxmanifest.template"
$makeappx = Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin\10.0.26100.0\x64\makeappx.exe"
$sourceExe = Join-Path $staging "SynbaiOffice.exe"
$sourceLogo = Join-Path $root "assets\logo\synbai-office-mark.png"
$output = Join-Path $distRoot "SynbaiOffice-$Version-x64.msix"

foreach ($required in @($staging, $sourceExe, $sourceLogo, $manifestTemplate, $makeappx)) {
    if (-not (Test-Path -LiteralPath $required)) { throw "Required MSIX input is missing: $required" }
}
$exeSignature = Get-AuthenticodeSignature -LiteralPath $sourceExe
if ($exeSignature.Status -ne "Valid" -or $exeSignature.SignerCertificate.Subject -notmatch "CN=PLOESTEANU DAN VICTOR PFA") {
    throw "The packaged SynbaiOffice.exe must have a valid Azure Artifact Signing signature."
}

New-Item -ItemType Directory -Path $distRoot -Force | Out-Null
foreach ($generatedPath in @($packageRoot, $verifyRoot)) {
    $resolved = [System.IO.Path]::GetFullPath($generatedPath)
    $allowedPrefix = [System.IO.Path]::GetFullPath($distRoot) + [System.IO.Path]::DirectorySeparatorChar
    if (-not $resolved.StartsWith($allowedPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clean path outside the MSIX output directory: $resolved"
    }
    if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Recurse -Force }
}

New-Item -ItemType Directory -Path $packageRoot -Force | Out-Null
Get-ChildItem -LiteralPath $staging -Force |
    Where-Object { $_.Name -ne "engines" } |
    Copy-Item -Destination $packageRoot -Recurse -Force
$assetRoot = Join-Path $packageRoot "Assets"
New-Item -ItemType Directory -Path $assetRoot -Force | Out-Null
Add-Type -AssemblyName System.Drawing

function Write-ResizedPng([string]$Source, [string]$Destination, [int]$Width, [int]$Height) {
    $sourceImage = [System.Drawing.Image]::FromFile($Source)
    $bitmap = [System.Drawing.Bitmap]::new($Width, $Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.Clear([System.Drawing.Color]::Transparent)
        $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.DrawImage($sourceImage, 0, 0, $Width, $Height)
        $bitmap.Save($Destination, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $graphics.Dispose()
        $bitmap.Dispose()
        $sourceImage.Dispose()
    }
}

Write-ResizedPng $sourceLogo (Join-Path $assetRoot "StoreLogo.png") 50 50
Write-ResizedPng $sourceLogo (Join-Path $assetRoot "Square44x44Logo.png") 44 44
Write-ResizedPng $sourceLogo (Join-Path $assetRoot "Square150x150Logo.png") 150 150

$manifest = Get-Content -LiteralPath $manifestTemplate -Raw
$manifest = $manifest.Replace("__IDENTITY_NAME__", $IdentityName).Replace("__VERSION__", $Version)
[System.IO.File]::WriteAllText((Join-Path $packageRoot "AppxManifest.xml"), $manifest, [System.Text.UTF8Encoding]::new($false))

& $makeappx pack /d $packageRoot /p $output /o
if ($LASTEXITCODE -ne 0) { throw "MakeAppx package creation failed." }

& $makeappx unpack /p $output /d $verifyRoot /o
if ($LASTEXITCODE -ne 0) { throw "MakeAppx verification extraction failed." }
$unpackedManifest = [xml](Get-Content -LiteralPath (Join-Path $verifyRoot "AppxManifest.xml") -Raw)
$identity = $unpackedManifest.Package.Identity
if ($identity.Name -ne $IdentityName -or
    $identity.Publisher -ne "CN=D5CE8D07-29FA-41D0-8F80-CE121122EAFC" -or
    $identity.Version -ne $Version -or $identity.ProcessorArchitecture -ne "x64") {
    throw "Unpacked MSIX identity/version does not match the requested Store package."
}
$sourceHash = (Get-FileHash -LiteralPath $sourceExe -Algorithm SHA256).Hash
$packageExe = Join-Path $verifyRoot "SynbaiOffice.exe"
$packageExeHash = (Get-FileHash -LiteralPath $packageExe -Algorithm SHA256).Hash
if ($sourceHash -ne $packageExeHash) { throw "The packaged EXE differs from the signed release EXE." }

Remove-Item -LiteralPath $verifyRoot -Recurse -Force
$hash = (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash.ToLowerInvariant()
[System.IO.File]::WriteAllText("$output.sha256", "$hash`n", [System.Text.Encoding]::ASCII)
Write-Output "Store submission MSIX created and unpack-verified. SHA256: $hash"
Write-Output "The outer MSIX is intentionally unsigned; Partner Center signs Store packages during publishing."
