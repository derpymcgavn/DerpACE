param(
    [string]$Output = (Join-Path $PSScriptRoot 'DerptideSetup.exe'),
    [string]$CatalogPath = (Join-Path $PSScriptRoot 'servers.json')
)

$ErrorActionPreference = 'Stop'
$dotnet = (Get-Command dotnet.exe -ErrorAction Stop).Source
$sdk = Get-ChildItem -LiteralPath (Join-Path (Split-Path $dotnet) 'sdk') -Directory |
    Where-Object { $_.Name -match '^\d+\.\d+\.\d+$' } |
    Sort-Object { [version]$_.Name } -Descending |
    Select-Object -First 1
if (-not $sdk) { throw 'Install a .NET SDK to build the launcher.' }
$compiler = Join-Path $sdk.FullName 'Roslyn\bincore\csc.dll'
$framework = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
if (-not (Test-Path -LiteralPath (Join-Path $framework 'mscorlib.dll'))) {
    throw 'Install the .NET Framework 4.8 Developer Pack to build the launcher.'
}
$references = @('mscorlib', 'System', 'System.Core', 'System.Drawing', 'System.Windows.Forms', 'System.Security',
    'System.IO.Compression', 'System.Net.Http', 'System.Web.Extensions', 'Microsoft.CSharp') |
    ForEach-Object { '-reference:' + (Join-Path $framework ($_.ToString() + '.dll')) }
$sources = Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File | ForEach-Object FullName
$manifest = Join-Path $PSScriptRoot 'app.manifest'
$icon = Join-Path $PSScriptRoot 'Derptide.ico'
$catalog = (Resolve-Path -LiteralPath $CatalogPath).Path
$addons = Join-Path $PSScriptRoot 'Install-Addons.ps1'
$outputFile = [IO.Path]::GetFullPath($Output)
& $dotnet $compiler -nologo -noconfig -nostdlib+ -langversion:latest -target:winexe -optimize+ -deterministic+ `
    "-out:$outputFile" "-win32manifest:$manifest" "-win32icon:$icon" "-resource:$catalog,Derptide.servers.json" "-resource:$addons,Derptide.Install-Addons.ps1" @references @sources
if ($LASTEXITCODE -ne 0) { throw "The compiler returned $LASTEXITCODE." }
Get-Item -LiteralPath $outputFile
