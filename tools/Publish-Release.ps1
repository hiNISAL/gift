[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Tag,
    [switch]$ChecksumsOnly
)

$ErrorActionPreference = 'Stop'
if ($Tag -cnotmatch '\Av(?:0|[1-9][0-9]*)(?:\.(?:0|[1-9][0-9]*)){2}(?:-[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*)?\z') {
    throw "Expected a tag like v1.2.3 or v1.2.3-rc.1."
}

$root = Split-Path -Parent $PSScriptRoot
$version = $Tag.Substring(1)
$release = Join-Path $root "artifacts/release/$Tag"
$prefix = Join-Path $release "Gift-$Tag-win-x64"
$bundle = "$prefix-with-cli.zip"
New-Item -ItemType Directory -Path $release -Force | Out-Null

function Publish-GiftExecutable([string]$variant) {
    $cli = $variant -eq 'cli'
    $project = if ($cli) { 'src/Gift.Cli/Gift.Cli.csproj' } else { 'src/Gift/Gift.csproj' }
    $fileName = if ($cli) { 'gift-cli.exe' } else { 'Gift.exe' }
    $standalone = ($variant -ne 'framework-dependent').ToString().ToLowerInvariant()
    $publish = Join-Path $root "artifacts/publish/$variant"
    dotnet publish (Join-Path $root $project) -c Release -r win-x64 -o $publish --self-contained $standalone `
        "-p:Version=$version" -p:PublishSingleFile=true -p:DebugType=None `
        -p:IncludeNativeLibrariesForSelfExtract=true "-p:EnableCompressionInSingleFile=$standalone" `
        "-p:PublishTrimmed=$cli" | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "Publishing $variant failed (exit $LASTEXITCODE)."
    }

    # Never ship just the EXE if a new dependency also needs adjacent files.
    $files = @(Get-ChildItem -LiteralPath $publish -File -Recurse -Force)
    if ($files.Count -ne 1 -or $files[0].Name -cne $fileName -or $files[0].DirectoryName -ne $publish) {
        throw "Expected a single $fileName in $publish. Found: $($files.FullName -join ', ')"
    }
    if ($files[0].VersionInfo.ProductVersion.Split('+')[0] -cne $version) {
        throw "The product version in $variant does not match $Tag."
    }

    return $files[0].FullName
}

if (!$ChecksumsOnly) {
    $standalone = Publish-GiftExecutable 'standalone'
    $frameworkDependent = Publish-GiftExecutable 'framework-dependent'
    $cli = Publish-GiftExecutable 'cli'
    Copy-Item -LiteralPath $standalone -Destination "$prefix-standalone.exe" -Force
    Copy-Item -LiteralPath $frameworkDependent -Destination "$prefix-framework-dependent.exe" -Force

    # Both binaries are already compressed. Only archive these two exact files at the ZIP root.
    Compress-Archive -LiteralPath $standalone, $cli -DestinationPath $bundle -CompressionLevel NoCompression -Force
}

$assets = foreach ($variant in 'standalone', 'framework-dependent') {
    $path = "$prefix-$variant.exe"
    $asset = Get-Item -LiteralPath $path
    if ($asset.VersionInfo.ProductVersion.Split('+')[0] -cne $version) {
        throw "The product version in $path does not match $Tag."
    }
    $asset
}

$zip = [IO.Compression.ZipFile]::OpenRead($bundle)
try {
    if ($zip.Entries.Count -ne 2 -or $zip.GetEntry('Gift.exe').Length -ne $assets[0].Length -or
        $zip.GetEntry('gift-cli.exe').Length -le 0) {
        throw "Expected only Gift.exe and gift-cli.exe in $bundle."
    }
}
finally {
    $zip.Dispose()
}
$assets += Get-Item -LiteralPath $bundle

# Hash the final files, including any code signature. MD5 is for compatibility only.
foreach ($algorithm in 'SHA256', 'MD5') {
    $checksums = foreach ($asset in $assets) {
        $hash = (Get-FileHash -LiteralPath $asset.FullName -Algorithm $algorithm).Hash.ToLowerInvariant()
        "$hash  $($asset.Name)"
    }
    # Unix checksum tools expect LF, with two spaces before the file name.
    Set-Content -LiteralPath (Join-Path $release "${algorithm}SUMS.txt") -Encoding ASCII -NoNewline `
        -Value (($checksums -join "`n") + "`n")
}
Write-Output "Release files in $release"
