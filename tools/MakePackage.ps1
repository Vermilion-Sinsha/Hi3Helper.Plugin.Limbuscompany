# Generates manifest.json for the published plugin DLL and packs an
# installable ZIP in the naming format used by Collapse plugin releases:
#   LimbusCompany_<version>_API-<apiVersion>_<YYYYMMDD>.zip
# The manifest format follows Hi3Helper.Plugin.Core's PluginManifest class:
# every asset lists its relative path, size and MD5 hash (Base64).
param(
    [Parameter(Mandatory = $true)][string]$PublishDir,
    [Parameter(Mandatory = $true)][string]$PackageDir,
    [string]$Version = "1.0.0.0",
    [string]$ApiVersion = "0.1.6.0"
)

$ErrorActionPreference = "Stop"

$dllName = "LimbusCompany.dll"
$dllPath = Join-Path $PublishDir $dllName
if (-not (Test-Path $dllPath)) {
    throw "Published DLL not found: $dllPath"
}

# Collect runtime files to ship (the plugin DLL and its native companions, if any).
$assetFiles = Get-ChildItem -Path $PublishDir -File |
    Where-Object { $_.Extension -in ".dll", ".exe" -and $_.Name -notlike "*.pdb" }

$assets = @()
foreach ($file in $assetFiles) {
    $md5 = [System.Security.Cryptography.MD5]::Create()
    try {
        $stream = [System.IO.File]::OpenRead($file.FullName)
        try { $hash = $md5.ComputeHash($stream) } finally { $stream.Dispose() }
    } finally { $md5.Dispose() }

    $assets += [ordered]@{
        FilePath = $file.Name
        Size     = $file.Length
        FileHash = [System.Convert]::ToBase64String($hash)
    }
}

$now = Get-Date
$manifest = [ordered]@{
    PluginVersion         = $Version
    PluginStandardVersion = $ApiVersion
    PluginCreationDate    = "2026-11-28T00:00:00+09:00"
    PluginAlternativeIcon = "https://play-lh.googleusercontent.com/mnqUeIK2w48bqiVf9w3h-6w0SuHrwx1Xh5DFhHHjgcu9x29qGIzs4EO9QeWtmZ42YzPOC29uU2Q73h25Nz9PCQ=s512"
    ManifestDate          = $now.ToString("yyyy-MM-ddTHH:mm:sszzz")
    MainLibraryName       = $dllName
    MainPluginName        = "Limbus Company Plugin"
    MainPluginAuthor      = "Vermilion-Shinsha"
    MainPluginDescription = "A plugin for Limbus Company in Collapse Launcher"
    Assets                = $assets
}

$stageDir = Join-Path $PackageDir "LimbusCompany"
New-Item -ItemType Directory -Force -Path $stageDir | Out-Null

foreach ($file in $assetFiles) {
    Copy-Item $file.FullName -Destination $stageDir
}
$manifest | ConvertTo-Json -Depth 5 | Set-Content -Path (Join-Path $stageDir "manifest.json") -Encoding UTF8

$zipName = "LimbusCompany_${Version}_API-${ApiVersion}_$($now.ToString('yyyyMMdd')).zip"
$zipPath = Join-Path $PackageDir $zipName
if (Test-Path $zipPath) { Remove-Item $zipPath }
Compress-Archive -Path (Join-Path $stageDir "*") -DestinationPath $zipPath

Write-Host "Package created: $zipPath"
