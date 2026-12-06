[CmdletBinding(DefaultParameterSetName='File')]
param(
    [Parameter(Mandatory)][string]$ClientFolder,
    [string]$ClientExe,
    [Parameter(Mandatory, ParameterSetName='File')][string]$Output,
    [Parameter(Mandatory, ParameterSetName='Stream')][IO.Stream]$OutputStream
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$source = (Resolve-Path -LiteralPath $ClientFolder).Path
$required = @('acclient.exe', 'client_cell_1.dat', 'client_portal.dat', 'client_local_English.dat')
$optional = @('client_highres.dat', 'chatclient.dll', 'corestrings.dll', 'dbghelp.dll', 'glsclient.dll',
    'Keystone.dll', 'KeystoneIMEUI.dll', 'MSVCP70.dll', 'MSVCP71.dll', 'msvcr70.dll', 'msvci70.dll', 'msvcr71.dll', 'patchclient.dll',
    'selfpatch.dll', 'theapdll.dll', 'unicows.dll', 'zlib1.dll', 'turbine_logo_ac.avi')

$assets = [ordered]@{}
foreach ($name in ($required + $optional)) {
    $assetPath = if ($name -eq 'acclient.exe' -and $ClientExe) { $ClientExe } else { Join-Path $source $name }
    $asset = Get-Item -LiteralPath $assetPath -ErrorAction SilentlyContinue
    if ($asset -and -not $asset.PSIsContainer -and $asset.Length -gt 0) {
        $assets[$name] = $asset.FullName
    } elseif ($name -in $required) {
        throw "The client is missing $name in $source."
    }
}

function Write-Pack([IO.Stream]$stream) {
    $archive = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create, $true)
    try {
        foreach ($name in $assets.Keys) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $assets[$name], $name,
                [IO.Compression.CompressionLevel]::Fastest) | Out-Null
        }
    } finally { $archive.Dispose() }
}

if ($PSCmdlet.ParameterSetName -eq 'Stream') {
    Write-Pack $OutputStream
    return
}

$outputPath = [IO.Path]::GetFullPath($Output)
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($outputPath)) | Out-Null
$temporary = $outputPath + '.' + [guid]::NewGuid().ToString('N') + '.part'
try {
    $stream = [IO.File]::Open($temporary, [IO.FileMode]::CreateNew)
    try { Write-Pack $stream } finally { $stream.Dispose() }
    Move-Item -LiteralPath $temporary -Destination $outputPath -Force
} finally {
    if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary }
}
Get-FileHash -LiteralPath $outputPath -Algorithm SHA256
