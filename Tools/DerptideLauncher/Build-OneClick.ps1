param(
    [Parameter(Mandatory)][string]$StagingDirectory,
    [Parameter(Mandatory)][string]$Output,
    [string]$VirindiArchive,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$TestPackageSha256,
    [string]$TestFeedUrl = 'https://raw.githubusercontent.com/derpymcgavn/DerpACE/master/Releases/derp-test.json',
    [string]$TestPackageUrl = 'https://github.com/derpymcgavn/DerpACE/releases/download/derpace-2026-12-06-mounts-arsenal-v1/Derp-Test-Client-2026.12.06.1.zip',
    [string]$TestVersion = '2026.12.06.1'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$stage = (Resolve-Path -LiteralPath $StagingDirectory).Path
$packs = Join-Path $stage 'packs'
$catalog = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'servers.json') -Raw | ConvertFrom-Json
foreach ($address in @($TestFeedUrl, $TestPackageUrl)) {
    $uri = $null
    if (-not [Uri]::TryCreate($address, [UriKind]::Absolute, [ref]$uri) -or $uri.Scheme -ne 'https' -or $uri.UserInfo) {
        throw 'Test feed and package must use HTTPS without embedded credentials.'
    }
}
if ([string]::IsNullOrWhiteSpace($TestVersion) -or $TestVersion.Length -gt 60) { throw 'Test version is invalid.' }
if ($VirindiArchive) {
    $VirindiArchive = (Resolve-Path -LiteralPath $VirindiArchive).Path
    $addonHash = (Get-FileHash -LiteralPath $VirindiArchive -Algorithm SHA256).Hash
    if ($addonHash -ne 'D4E63BE2520F740E77092206139EE3B47F5BD05804F28CAFFC0992BB84511BBF') {
        throw 'Use the reviewed virindi-offline-installer-1.1.zip with this release.'
    }
    $catalog | Add-Member -NotePropertyName addonArchiveSha256 -NotePropertyValue $addonHash
}
$release = [ordered]@{ derptide = 'derptide.zip'; classic = 'classic.zip' }
$checksums = @{}
foreach ($name in ($release.Values | Select-Object -Unique)) {
    $checksums[$name] = (Get-FileHash -LiteralPath (Join-Path $packs $name) -Algorithm SHA256).Hash
}
$classicWorld = $catalog.servers | Where-Object id -eq 'classic'
$classicArchive = [IO.Compression.ZipFile]::OpenRead((Join-Path $packs $release.classic))
try {
    $entry = $classicArchive.GetEntry('acclient.exe')
    if (-not $entry) { throw 'The Classic pack must include its Infiltration executable as acclient.exe.' }
    $stream = $entry.Open()
    try { $clientHash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash } finally { $stream.Dispose() }
    if ($clientHash -ne $classicWorld.requiredClientSha256) {
        throw 'The Classic pack needs the Infiltration executable. Build it with Pack-Client.ps1 -ClientExe <path-to-acclient_Infiltration.exe>.'
    }
} finally { $classicArchive.Dispose() }
foreach ($world in $catalog.servers) {
    $world.useEndOfRetail = $false
    if ($world.id -eq 'test') {
        $world.feed = $TestFeedUrl
        $world.package = [ordered]@{
            version = $TestVersion
            url = $TestPackageUrl
            sha256 = $TestPackageSha256.ToUpperInvariant()
            overlayEndOfRetail = $false
        }
        continue
    }
    $filename = $release[$world.id]
    $world.feed = ''
    $world.package = [ordered]@{
        version = "$($world.name) starter pack"
        bundleFile = $filename
        sha256 = $checksums[$filename]
    }
}
$bundleCatalog = Join-Path $stage 'bundle-catalog.json'
$catalog | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $bundleCatalog -Encoding UTF8
$setup = Join-Path $stage 'DerptideSetup.exe'
& (Join-Path $PSScriptRoot 'Build.ps1') -Output $setup -CatalogPath $bundleCatalog | Out-Null

$guide = Join-Path $stage 'Start Here.txt'
@'
Derptide One-Click Setup

1. Extract the entire ZIP to a folder on your PC.
2. From that folder, run DerptideSetup.exe and choose Install launcher.
3. Pick Derptide, Derptide Classic, or Derp Test and click Install game files.
4. Enter your account, optionally check Remember this account on this PC, and click Play.

Derptide and Derptide Classic install from their unchanged included packs.
Derp Test downloads its matched client and current mount/weapon DATs over HTTPS.
Only Derp Test checks the release feed when Play is clicked.
Keep the extracted setup folder for adding a world later or repairing its game files.
If you move that folder, rerun its DerptideSetup.exe to reconnect the packs.

Game files > Import ZIP lets you apply a newer DAT pack to the selected world.
Game files > Repair / reinstall restores that world's configured release.
For a local Test DAT import, use Game files > Play installed version to keep
that import; normal Play checks the Test feed and may restore the release.
If you installed Classic from the earlier bundle, run this setup and select
Derptide Classic > Install game files to replace the earlier executable.
'@ | Set-Content -LiteralPath $guide -Encoding UTF8
if ($VirindiArchive) {
    @'

Optional add-ons
Choose Decal only or Decal + Virindi plugins in Setup, or open Add-ons from the
launcher after installing a world. Windows asks for administrator approval.
Close Asheron's Call and Decal Agent before installing. Setup installs missing
prerequisites first, then Decal, then Virindi if you selected it.
If setup requests a restart, reopen Add-ons afterward to continue.
'@ | Add-Content -LiteralPath $guide -Encoding UTF8
}

$outputPath = [IO.Path]::GetFullPath($Output)
$partial = $outputPath + '.' + [guid]::NewGuid().ToString('N') + '.part'
try {
    $archive = [IO.Compression.ZipFile]::Open($partial, [IO.Compression.ZipArchiveMode]::Create)
    try {
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $setup, 'DerptideSetup.exe') | Out-Null
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $guide, 'Start Here.txt') | Out-Null
        foreach ($name in ($release.Values | Select-Object -Unique)) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, (Join-Path $packs $name), "packs/$name",
                [IO.Compression.CompressionLevel]::NoCompression) | Out-Null
        }
        if ($VirindiArchive) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $VirindiArchive,
                'addons/virindi-offline-installer-1.1.zip', [IO.Compression.CompressionLevel]::NoCompression) | Out-Null
        }
    } finally { $archive.Dispose() }
    if ((Get-Item -LiteralPath $partial).Length -ge 2GB) {
        throw 'The one-click ZIP must stay below the GitHub release asset limit of 2 GiB. Keep the Test client as a separate HTTPS download.'
    }
    Move-Item -LiteralPath $partial -Destination $outputPath -Force
} finally {
    if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial }
}
Get-Item -LiteralPath $outputPath
