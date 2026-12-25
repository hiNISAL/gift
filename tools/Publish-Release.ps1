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
$project = Join-Path $root 'src/Gift/Gift.csproj'
$version = $Tag.Substring(1)
$release = Join-Path $root "artifacts/release/$Tag"
New-Item -ItemType Directory -Path $release -Force | Out-Null

function Publish-GiftExecutable([string]$variant, [string]$destination) {
    $standalone = ($variant -eq 'standalone').ToString().ToLowerInvariant()
    $publish = Join-Path $root "artifacts/publish/$variant"
    dotnet publish $project -c Release -r win-x64 -o $publish --self-contained $standalone `
        "-p:Version=$version" -p:PublishSingleFile=true -p:DebugType=None `
        -p:IncludeNativeLibrariesForSelfExtract=true "-p:EnableCompressionInSingleFile=$standalone"
    if ($LASTEXITCODE -ne 0) {
        throw "Publishing $variant failed (exit $LASTEXITCODE)."
    }

    # Never ship just the EXE if a new dependency also needs adjacent files.
    $files = @(Get-ChildItem -LiteralPath $publish -File -Recurse -Force)
    if ($files.Count -ne 1 -or $files[0].FullName -ne (Join-Path $publish 'Gift.exe')) {
        throw "Expected a single Gift.exe in $publish. Check publish output before releasing."
    }
    if ($files[0].VersionInfo.ProductVersion.Split('+')[0] -cne $version) {
        throw "The product version in $variant does not match $Tag."
    }

    Copy-Item -LiteralPath $files[0].FullName -Destination $destination -Force
}

$assets = foreach ($variant in 'standalone', 'framework-dependent') {
    $path = Join-Path $release "Gift-$Tag-win-x64-$variant.exe"
    if (!$ChecksumsOnly) {
        Publish-GiftExecutable $variant $path | Out-Host
    }
    $asset = Get-Item -LiteralPath $path
    if ($asset.VersionInfo.ProductVersion.Split('+')[0] -cne $version) {
        throw "The product version in $path does not match $Tag."
    }
    $asset
}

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
