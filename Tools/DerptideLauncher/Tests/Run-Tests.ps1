param(
    [Parameter(Mandatory)][string]$NativeClient,
    [Parameter(Mandatory)][string]$ClassicClient,
    [Parameter(Mandatory)][string]$OriginalSource,
    [Parameter(Mandatory)][string]$ReportDirectory
)
$ErrorActionPreference='Stop'
$source=Split-Path $PSScriptRoot
$dotnet=(Get-Command dotnet.exe).Source
$sdk=Get-ChildItem -LiteralPath (Join-Path (Split-Path $dotnet) 'sdk') -Directory |
    Where-Object Name -Match '^\d+\.\d+\.\d+$' | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
$framework=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
$refs=@('mscorlib','System','System.Core','System.Drawing','System.Windows.Forms','System.Security','System.IO.Compression','System.Net.Http','System.Web.Extensions','Microsoft.CSharp') |
    ForEach-Object { '-reference:'+(Join-Path $framework "$_.dll") }
$exe=Join-Path $PSScriptRoot 'Launcher040Tests.exe'
$inputs=@(Get-ChildItem -LiteralPath $source -File -Filter '*.cs' | ForEach-Object FullName)
$inputs+=Join-Path $PSScriptRoot 'Launcher040Tests.cs'
& $dotnet (Join-Path $sdk.FullName 'Roslyn/bincore/csc.dll') -nologo -noconfig -nostdlib+ -langversion:latest -target:exe -main:Launcher040Tests -optimize+ -deterministic+ "-out:$exe" "-resource:$(Join-Path $source 'servers.json'),Derptide.servers.json" "-resource:$(Join-Path $source 'Install-Addons.ps1'),Derptide.Install-Addons.ps1" @refs @inputs
if($LASTEXITCODE -ne 0){throw 'Test compilation failed'}
& $exe $NativeClient $ClassicClient $OriginalSource ([IO.Path]::GetFullPath($ReportDirectory)) $source
if($LASTEXITCODE -ne 0){throw 'Launcher tests failed'}
