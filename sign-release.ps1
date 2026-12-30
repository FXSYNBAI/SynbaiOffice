param(
    [string]$Version = "0.2.1",
    [ValidateSet("Executable", "Installer")]
    [string]$Target = "Executable"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$tenantId = "11790f92-f62e-4a2b-9df7-e87b0b9e9292"
$accountName = "synbai"
$profileName = "SynbaiPublic"
$endpoint = "https://plc.codesigning.azure.net"

$az = Join-Path $env:USERPROFILE "Desktop\Synbai_Nexus_definitive_edition_MT5_build_kit\.azurecli\Scripts\az.bat"
if (-not (Test-Path -LiteralPath $az -PathType Leaf)) {
    $azCommand = Get-Command az.cmd -ErrorAction SilentlyContinue
    if ($azCommand) { $az = $azCommand.Source }
}
$dlib = Join-Path $env:LOCALAPPDATA "Microsoft\MicrosoftArtifactSigningClientTools\Azure.CodeSigning.Dlib.dll"
$sdkRoot = Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin"
$signtool = Get-ChildItem -Path $sdkRoot -Filter signtool.exe -Recurse -ErrorAction Stop |
    Where-Object FullName -Match "\\x64\\signtool\.exe$" |
    Sort-Object { [version]$_.Directory.Parent.Name } -Descending |
    Select-Object -First 1 -ExpandProperty FullName

$artifact = if ($Target -eq "Executable") {
    Join-Path $root "publish\SynbaiOffice.exe"
} else {
    Join-Path $root "dist\SynbaiOfficeSetup-$Version.exe"
}
foreach ($required in @($az, $dlib, $signtool, $artifact)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) {
        throw "Required signing input is missing: $required"
    }
}

$accountTenant = & $az account show --query tenantId --output tsv 2>$null
if ($LASTEXITCODE -ne 0 -or $accountTenant -ne $tenantId) {
    & $az login --tenant $tenantId
    if ($LASTEXITCODE -ne 0) { throw "Azure CLI sign-in did not complete." }
}
$tokenJson = & $az account get-access-token --tenant $tenantId --resource "https://codesigning.azure.net" --output json 2>$null
if ($LASTEXITCODE -ne 0 -or -not $tokenJson) { throw "Azure CLI cannot obtain an Artifact Signing access token." }
$null = $tokenJson | ConvertFrom-Json

$metadata = Join-Path ([System.IO.Path]::GetTempPath()) ("artifact-signing-" + [guid]::NewGuid().ToString("N") + ".json")
$originalPath = $env:PATH
try {
    # Azure.CodeSigning.Dlib uses AzureCliCredential internally. Add the local
    # project Azure CLI to PATH so the dlib can find the same signed-in CLI.
    $env:PATH = "$(Split-Path -Parent $az);$originalPath"
    $metadataContent = @{
        Endpoint = $endpoint
        CodeSigningAccountName = $accountName
        CertificateProfileName = $profileName
        CorrelationId = "synbai-office-$Version-$Target-$([guid]::NewGuid().ToString('N'))"
        ExcludeCredentials = @("ManagedIdentityCredential", "WorkloadIdentityCredential", "SharedTokenCacheCredential", "VisualStudioCredential", "VisualStudioCodeCredential", "AzurePowerShellCredential", "AzureDeveloperCliCredential", "InteractiveBrowserCredential")
    } | ConvertTo-Json -Depth 4
    [System.IO.File]::WriteAllText($metadata, $metadataContent, [System.Text.UTF8Encoding]::new($false))

    & $signtool sign /v /fd SHA256 /tr "http://timestamp.acs.microsoft.com" /td SHA256 /dlib $dlib /dmdf $metadata $artifact
    if ($LASTEXITCODE -ne 0) { throw "Azure Artifact Signing failed for $([System.IO.Path]::GetFileName($artifact))." }
    & $signtool verify /pa /all /v $artifact
    if ($LASTEXITCODE -ne 0) { throw "SignTool verification failed for $([System.IO.Path]::GetFileName($artifact))." }

    $signature = Get-AuthenticodeSignature -LiteralPath $artifact
    if ($signature.Status -ne "Valid") { throw "Authenticode status is $($signature.Status) for $([System.IO.Path]::GetFileName($artifact))." }
    if ($signature.SignerCertificate.Subject -notmatch "CN=PLOESTEANU DAN VICTOR PFA") {
        throw "Unexpected application signer for $([System.IO.Path]::GetFileName($artifact))."
    }

    $hash = (Get-FileHash -LiteralPath $artifact -Algorithm SHA256).Hash.ToLowerInvariant()
    [System.IO.File]::WriteAllText("$artifact.sha256", "$hash`n", [System.Text.Encoding]::ASCII)
    Write-Output "$([System.IO.Path]::GetFileName($artifact)): Authenticode valid; SHA256 $hash"
}
finally {
    $env:PATH = $originalPath
    Remove-Item -LiteralPath $metadata -Force -ErrorAction SilentlyContinue
}
