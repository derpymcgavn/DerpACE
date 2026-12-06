<#
  Offline re-creation of VirindiInstaller 1.0.0.8 (PCW 2009).

  The original installer fetched an update list from virindi.net, downloaded
  one signed <component>.tar.gz per plugin, extracted it into
  <InstallDir>\<Component>, imported <component>.reg (with {INSTPATH} replaced),
  then ran <component>.bat, which used vgwget.exe to download extra *.gz helper
  files from http://www.virindi.net/plugins/updates/.

  This script does the same steps from the local .\updates folder:
    - extracts the same tarballs
    - imports the same .reg files into the 32-bit registry view Decal reads
    - runs the same .bat files, with each vgwget download rewritten to
      decompress the matching .gz from .\updates instead

  Adapted from the supplied Virindi offline installer for Derptide Setup. The
  Derptide launcher elevates this step. Admin rights are
  needed for HKLM and for the DLLs the VVS/VHS/VGI scripts put in SysWOW64.

  Runs in Windows PowerShell 5.1.
#>
param(
    # Original default on Vista+: <drive of Program Files (x86)>\Games\VirindiPlugins.
    [string]$InstallDir = (Join-Path ([IO.Path]::GetPathRoot($(if (${env:ProgramFiles(x86)}) { ${env:ProgramFiles(x86)} } else { $env:ProgramFiles }))) 'Games\VirindiPlugins'),
    [string[]]$Components,
    [switch]$Yes,
    [switch]$DecalOnly,
    [string]$GameFolder,
    [string]$LogPath,
    [switch]$KeepScripts,
    [switch]$NoIconFix,
    # Internal: used by the vgwget replacement that the rewritten .bat files call.
    [string]$LocalGetName,
    [string]$LocalGetDest
)

$ErrorActionPreference = 'Stop'
$ScriptPath = $MyInvocation.MyCommand.Path
$Root = Split-Path -Parent $ScriptPath
$Updates = Join-Path $Root 'updates'

function Expand-GzFile([string]$Source, [string]$Dest) {
    $in = [IO.File]::OpenRead($Source)
    try {
        $gz = New-Object IO.Compression.GZipStream($in, [IO.Compression.CompressionMode]::Decompress)
        $out = [IO.File]::Create($Dest)
        try {
            $buf = New-Object byte[] 65536
            while (($n = $gz.Read($buf, 0, $buf.Length)) -gt 0) { $out.Write($buf, 0, $n) }
            return $out.Length
        } finally { $out.Close(); $gz.Close() }
    } finally { $in.Close() }
}

# ---- vgwget replacement mode ---------------------------------------------
if ($LocalGetName) {
    $src = Join-Path $Updates $LocalGetName
    $dest = $LocalGetDest
    if (-not [IO.Path]::IsPathRooted($dest)) { $dest = Join-Path (Get-Location).ProviderPath $dest }
    Write-Host "vgwget (local) $LocalGetName"
    if (-not (Test-Path -LiteralPath $src)) { Write-Host "ERROR: $src not found."; exit 1 }
    $len = Expand-GzFile $src $dest
    Write-Host "$LocalGetDest written, $len bytes decompressed."
    exit 0
}

# ---- component table (same order and folder names as the original install) --
function New-Component($Key, $Name, $Dir, $Guid) {
    New-Object PSObject -Property @{ Key = $Key; Name = $Name; Dir = $Dir; Guid = $Guid }
}
$All = @(
    (New-Component 'vt'        'Virindi Tank'                    'VirindiTank'                   '{642F1F48-16BE-48BF-B1D4-286652C4533E}'),
    (New-Component 'vvs'       'Virindi View Service'            'VirindiViewService'            '{DBAC9286-B38D-4570-961F-D4D9349AE3D4}'),
    (New-Component 'vi2'       'Virindi Integrator2'             'VirindiIntegrator2'            '{7882AE88-CB68-4C98-BB94-90204C2D2156}'),
    (New-Component 'vauf'      'Virindi Automatic Updates Filter' 'VirindiAutomaticUpdatesFilter' '{108ED493-48AD-42A6-AADC-EF773E4F185A}'),
    (New-Component 'vr'        'Virindi Reporter'                'VirindiReporter'               '{8C70FF56-0E53-4265-9E19-C4534A8D3AA8}'),
    (New-Component 'vcs5'      'Virindi Chat System 5'           'VirindiChatSystem5'            '{0A7B25AC-79A9-4F6A-9751-419B87A7BB05}'),
    (New-Component 'vtclassic' 'Virindi Tank Classic Looter'     'VirindiTankClassicLooter'      '{8bc0d987-6eda-416a-b031-eb7f5acba221}'),
    (New-Component 'vhuds'     'Virindi HUDs'                    'VirindiHUDs'                   '{C6B1DF06-FF20-459E-8302-AA346CBFDA01}'),
    (New-Component 'vhs'       'Virindi Hotkey System'           'VirindiHotkeySystem'           '{ED7CC818-7159-461F-A833-4CA49E1C85B6}'),
    (New-Component 'vit'       'Virindi Item Tool'               'VirindiItemTool'               '{7BCA75A3-CC65-456B-BBB1-6383FB072B60}'),
    (New-Component 'vsense'    'Virindi Sense'                   'VirindiSense'                  '{8625358A-9ED1-4166-9CD6-8F9BBAD1359B}'),
    (New-Component 'goarrow'   'GoArrow (VVS Edition)'           'GoArrowVVSEdition'             '{5E8D5E3D-C04D-4976-98B6-9A8DCBC4212D}'),
    (New-Component 'sssort'    'SSSort (VVS Edition)'            'SSSortVVSEdition'              '{D77DAD0D-75C7-425d-96AE-E8B3E1366EF3}'),
    (New-Component 'vwt'       'Virindi Window Tool'             'VirindiWindowTool'             '{DCB2CFA5-BAB2-43C9-82C4-3C1616276862}'),
    (New-Component 'vgi'       'Virindi Global Inventory'        'VirindiGlobalInventory'        '{EB071330-DC65-4302-9CF9-6104B5B4C73B}')
)

$Is64 = Test-Path (Join-Path $env:WINDIR 'SysWOW64')
# The original installer was a 32-bit process, so its .bat files ran under 32-bit cmd.
$Cmd = if ($Is64) { Join-Path $env:WINDIR 'SysWOW64\cmd.exe' } else { Join-Path $env:WINDIR 'System32\cmd.exe' }
$SoftwareKey = if ($Is64) { 'HKLM:\SOFTWARE\Wow6432Node' } else { 'HKLM:\SOFTWARE' }

# Where is this component already installed, if anywhere? Mirrors the original's
# GetInstalledComponentInfo: find the GUID under one of Decal's four categories; a
# Decal.Adapter-surrogate plugin (or a loot plugin) lives at Path\Assembly; a COM
# component (VVS) is found through its CLSID's InprocServer32 CodeBase. The original
# updated such a component in place instead of installing a second copy.
function Get-ExistingInstallDir($c) {
    $adapterSurrogate = '{71A69713-6593-47EC-0002-0000000DECA1}'
    foreach ($cat in 'Plugins', 'NetworkFilters', 'Services', 'LootPlugins') {
        $k = "$SoftwareKey\Decal\$cat\$($c.Guid)"
        if (-not (Test-Path -LiteralPath $k)) { continue }
        $v = Get-ItemProperty -LiteralPath $k
        $surrogate = [string]$v.Surrogate
        if ($surrogate -eq $adapterSurrogate -or $cat -eq 'LootPlugins') {
            $asm = Join-Path ([string]$v.Path) ([string]$v.Assembly)
            if ($v.Path -and $v.Assembly -and (Test-Path -LiteralPath $asm)) { return ([string]$v.Path).TrimEnd('\') }
            return $null
        }
        if (-not $surrogate) {
            $clsid = "$SoftwareKey\Classes\CLSID\$($c.Guid)\InprocServer32"
            if (-not (Test-Path -LiteralPath $clsid)) { return $null }
            $s = Get-ItemProperty -LiteralPath $clsid
            $file = [string]$s.'(default)'
            if ($file -eq 'mscoree.dll') { $file = [string]$s.CodeBase }
            if ($file.StartsWith('file:///')) { $file = $file.Substring(8) }
            if ($c.Key -eq 'vvs') { $file = Join-Path (Split-Path -Parent $file) 'VirindiViewService.dll' }
            if ($file -and (Test-Path -LiteralPath $file)) { return (Split-Path -Parent $file).TrimEnd('\') }
            return $null
        }
    }
    return $null
}

# ---- tar extraction (the tarballs are flat, old-style v7 tar) -------------
function Read-Exact($Stream, [byte[]]$Buf, [int]$Count) {
    $off = 0
    while ($off -lt $Count) {
        $n = $Stream.Read($Buf, $off, $Count - $off)
        if ($n -le 0) { throw 'Unexpected end of archive' }
        $off += $n
    }
}

function Expand-TarGz([string]$Source, [string]$DestDir) {
    $extracted = @()
    $in = [IO.File]::OpenRead($Source)
    $gz = New-Object IO.Compression.GZipStream($in, [IO.Compression.CompressionMode]::Decompress)
    try {
        $hdr = New-Object byte[] 512
        $buf = New-Object byte[] 65536
        $ascii = [Text.Encoding]::ASCII
        while ($true) {
            Read-Exact $gz $hdr 512
            if ($hdr[0] -eq 0) { break }
            $name = $ascii.GetString($hdr, 0, 100).Split([char]0)[0]
            if ($ascii.GetString($hdr, 257, 5) -eq 'ustar') {
                $prefix = $ascii.GetString($hdr, 345, 155).Split([char]0)[0]
                if ($prefix) { $name = "$prefix/$name" }
            }
            $sizeText = $ascii.GetString($hdr, 124, 12).Trim([char]0, ' ')
            $size = if ($sizeText) { [Convert]::ToInt64($sizeText, 8) } else { 0 }
            $type = [char]$hdr[156]
            $rel = $name.Replace('/', '\').TrimStart('\')
            if ($rel -match '(^|\\)\.\.(\\|$)') { throw "Unsafe path in archive: $name" }
            $target = Join-Path $DestDir $rel

            if ($type -eq '5') {
                if (-not (Test-Path -LiteralPath $target)) { [void](New-Item -ItemType Directory -Path $target) }
            } elseif ($type -eq '0' -or $hdr[156] -eq 0) {
                $parent = Split-Path -Parent $target
                if (-not (Test-Path -LiteralPath $parent)) { [void](New-Item -ItemType Directory -Path $parent) }
                $out = [IO.File]::Create($target)
                try {
                    $left = $size
                    while ($left -gt 0) {
                        $want = [int][Math]::Min($left, $buf.Length)
                        Read-Exact $gz $buf $want
                        $out.Write($buf, 0, $want)
                        $left -= $want
                    }
                } finally { $out.Close() }
                $extracted += $rel
                Write-Host "Extracted new $rel"
            } else {
                # Other entry types: skip their data.
                $left = $size
                while ($left -gt 0) { $want = [int][Math]::Min($left, $buf.Length); Read-Exact $gz $buf $want; $left -= $want }
            }
            $pad = (512 - ($size % 512)) % 512
            if ($pad) { Read-Exact $gz $buf $pad }
        }
    } finally { $gz.Close(); $in.Close() }
    return $extracted
}

# ---- prerequisites -----------------------------------------------------------
# Found by scanning the plugin binaries: every plugin targets .NET 2.0;
# VVS/Integrator2/Hotkey System use Managed DirectX; WebControlWrapper.dll (VVS)
# needs the VC++ 2005 SP1 CRT 8.0.50727.762; everything loads through Decal.
$Prereqs = Join-Path $Root 'prereqs'
$SysDir32 = if ($Is64) { Join-Path $env:WINDIR 'SysWOW64' } else { Join-Path $env:WINDIR 'System32' }
# .NET 1.x/2.0 GAC (Managed DirectX) and .NET 4 GAC (Decal 2.9.8's Decal.Adapter).
$GacRoots = @('assembly\GAC', 'assembly\GAC_32', 'assembly\GAC_MSIL',
              'Microsoft.NET\assembly\GAC_32', 'Microsoft.NET\assembly\GAC_MSIL') |
            ForEach-Object { Join-Path $env:WINDIR $_ }

function Find-Gac([string]$Name, [string]$VersionDir) {
    foreach ($r in $GacRoots) {
        $d = Join-Path $r $Name
        if (Test-Path $d) {
            $hit = @(Get-ChildItem $d | Where-Object { $_.PSIsContainer -and $_.Name -like $VersionDir })
            if ($hit.Count) { return $r.Substring($env:WINDIR.Length + 1) + '\' + $Name + '\' + $hit[0].Name }
        }
    }
    return $null
}

function Test-NetFx35 {
    $k = 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v3.5'
    if (-not (Test-Path $k)) { return $false }
    return ((Get-ItemProperty $k -ErrorAction SilentlyContinue).Install -eq 1)
}

function Get-VC80Crt {
    # Any x86 VC80 CRT at or above 8.0.50727.762 satisfies the manifest (newer SP1
    # security updates install a publisher policy that redirects .762 to them).
    $best = $null
    $dirs = @(Get-ChildItem (Join-Path $env:WINDIR 'WinSxS') -Filter 'x86_microsoft.vc80.crt_1fc8b3b9a1e18e3b_*' -ErrorAction SilentlyContinue |
              Where-Object { $_.PSIsContainer })
    foreach ($d in $dirs) {
        $v = $d.Name.Split('_')[3]
        try { $ver = [Version]$v } catch { continue }
        if ($ver -ge [Version]'8.0.50727.762' -and ($best -eq $null -or $ver -gt $best)) { $best = $ver }
    }
    return $best
}

function New-Check($Name, $NeededBy, $Ok, $Detail, $Fix) {
    New-Object PSObject -Property @{ Name = $Name; NeededBy = $NeededBy; Ok = [bool]$Ok; Detail = $Detail; Fix = $Fix }
}

function Get-PrereqStatus {
    $r = @()
    $net = Test-NetFx35
    $r += New-Check '.NET Framework 3.5 (incl. 2.0)' 'all plugins, RegAsm, Managed DirectX' $net `
        $(if ($net) { 'enabled' } else { 'not enabled' }) 'netfx'

    # Same rule as the original (MsiQueryProductState == INSTALLED for this product code);
    # the WinSxS state is shown as detail only. Windows can carry a serviced copy of the
    # CRT in WinSxS without the redistributable package being installed.
    $vcProduct = '{7299052B-02A4-4627-81F2-1818DA5D550D}'
    $vcInstalled = [bool](@('HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall') |
        ForEach-Object { Join-Path $_ $vcProduct } | Where-Object { Test-Path -LiteralPath $_ })
    $vc = Get-VC80Crt
    $r += New-Check 'VC++ 2005 SP1 redistributable x86' 'VVS WebControlWrapper.dll' $vcInstalled `
        $("package $vcProduct $(if ($vcInstalled) { 'installed' } else { 'not installed' }); WinSxS CRT $(if ($vc) { "$vc" } else { 'absent' })") 'vcredist'

    foreach ($a in @(@('Microsoft.DirectX', '1.0.2902.0__31bf3856ad364e35', 'VVS, Integrator2'),
                     @('Microsoft.DirectX.Direct3D', '1.0.2902.0__31bf3856ad364e35', 'VVS'),
                     @('Microsoft.DirectX.Direct3DX', '1.0.2911.0__31bf3856ad364e35', 'VVS'),
                     @('Microsoft.DirectX.DirectInput', '1.0.2902.0__31bf3856ad364e35', 'Hotkey System'))) {
        $hit = Find-Gac $a[0] $a[1]
        $r += New-Check "Managed DirectX: $($a[0]) $($a[1].Split('_')[0])" $a[2] ($hit -ne $null) `
            $(if ($hit) { $hit } else { 'not in GAC' }) 'directx'
    }

    # Managed Direct3DX 1.0.2911 is a wrapper around the native d3dx9_33.dll.
    $d3dx = Join-Path $SysDir32 'd3dx9_33.dll'
    $ok = Test-Path -LiteralPath $d3dx
    $r += New-Check 'DirectX 9 D3DX native (d3dx9_33.dll, 32-bit)' 'Managed Direct3DX' $ok `
        $(if ($ok) { $d3dx } else { "missing from $SysDir32" }) 'directx'

    # Decal 2.9.8.3's native DLLs and DenAgent.exe are built with VC++ 2015+ (vcruntime140,
    # msvcp140, mfc140u). On a clean machine Decal Agent fails to start without them.
    $vc14Key = "$SoftwareKey\Microsoft\VisualStudio\14.0\VC\Runtimes\x86"
    $vc14 = Get-ItemProperty -LiteralPath $vc14Key -ErrorAction SilentlyContinue
    $vc14Files = @('vcruntime140.dll', 'msvcp140.dll', 'mfc140u.dll')
    $vc14Missing = @($vc14Files | Where-Object { -not (Test-Path -LiteralPath (Join-Path $SysDir32 $_)) })
    $vc14Ok = ($vc14 -and $vc14.Installed -eq 1 -and $vc14Missing.Count -eq 0)
    $r += New-Check 'VC++ 2015-2022 redistributable x86' 'Decal 2.9.8.3 (DenAgent.exe, Decal.dll, decalnet.dll, Inject.dll)' $vc14Ok `
        $(if ($vc14Ok) { "version $($vc14.Version); $($vc14Files -join ', ') in $SysDir32" }
          elseif ($vc14Missing.Count) { "missing from ${SysDir32}: $($vc14Missing -join ', ')" }
          else { 'runtime files present but the redistributable is not registered' }) 'vc14'

    # Decal 2.9.8.3 keeps Decal.Adapter.dll in its AgentPath folder, not the GAC.
    $decalKey = Test-Path "$SoftwareKey\Decal"
    $adapter = Find-Gac 'Decal.Adapter' '*'
    if (-not $adapter -and $decalKey) {
        $agent = (Get-ItemProperty "$SoftwareKey\Decal\Agent" -ErrorAction SilentlyContinue).AgentPath
        if ($agent) {
            $dll = Join-Path $agent 'Decal.Adapter.dll'
            if (Test-Path -LiteralPath $dll) { $adapter = $dll }
        }
    }
    $r += New-Check 'Decal (registry + Decal.Adapter)' 'all plugins' ($decalKey -and $adapter) `
        $(if ($decalKey -and $adapter) { $adapter } elseif ($decalKey) { 'registry key found, Decal.Adapter not in GAC or AgentPath' } else { 'no Decal registry key' }) 'decal'
    return $r
}

function Show-PrereqStatus($Status, [string]$Title) {
    Write-Host $Title
    Write-Host ('-' * $Title.Length)
    foreach ($s in $Status) {
        if ($s.Ok) { Write-Host '  [ OK ]      ' -ForegroundColor Green -NoNewline }
        else       { Write-Host '  [MISSING]   ' -ForegroundColor Red -NoNewline }
        Write-Host $s.Name
        Write-Host ("              needed by: {0}; {1}" -f $s.NeededBy, $s.Detail) -ForegroundColor DarkGray
    }
    Write-Host ''
}

function Assert-Prereq([string]$Fix, [string]$Title, [int]$ExitCode, [int[]]$Accepted = @(0)) {
    if ($ExitCode -in 1641, 3010) {
        Write-Host "$Title requires a restart. Restart Windows and run add-on setup again."
        exit 3010
    }
    if ($ExitCode -notin $Accepted) { throw "$Title failed with exit code $ExitCode." }
    $rows = @(Get-PrereqStatus | Where-Object { $_.Fix -eq $Fix })
    Show-PrereqStatus $rows "$Title - check after install"
    if (-not $rows.Count -or @($rows | Where-Object { -not $_.Ok }).Count) {
        throw "$Title is still missing after installation."
    }
}

function Format-Elapsed($Sw) {
    '{0}:{1:00}' -f [Math]::Floor($Sw.Elapsed.TotalMinutes), $Sw.Elapsed.Seconds
}

function Wait-WithProgress($Process, [string]$Activity) {
    [void]$Process.Handle   # without this, ExitCode can come back empty
    $sw = [Diagnostics.Stopwatch]::StartNew()
    do {
        Write-Progress -Id 2 -Activity $Activity -Status "$(Format-Elapsed $sw) elapsed"
    } while (-not $Process.WaitForExit(1000))
    $Process.WaitForExit()
    Write-Progress -Id 2 -Activity $Activity -Completed
    Write-Host "$Activity finished in $(Format-Elapsed $sw), exit code $($Process.ExitCode)"
}

function Install-Prereqs($Status) {
    $need = @{}
    foreach ($s in $Status) { if (-not $s.Ok) { $need[$s.Fix] = $true } }

    if ($need['vc14']) {
        $p = Start-Process -FilePath (Join-Path $Prereqs 'vc_redist.x86-2015-2022.exe') -ArgumentList '/install', '/quiet', '/norestart' -PassThru
        Wait-WithProgress $p 'Installing Visual C++ 2015-2022 x86'
        Assert-Prereq 'vc14' 'Visual C++ 2015-2022 x86' $p.ExitCode @(0, 1638)
    }

    if (-not $DecalOnly) {
        if ($need['netfx']) {
            $build = [int](Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion').CurrentBuildNumber
            if ($build -ge 28000) { exit 20 }
            Write-Host 'Enabling .NET Framework 3.5. Windows may download files from Windows Update.'
            $p = Start-Process -FilePath 'dism.exe' -ArgumentList '/Online', '/Enable-Feature', '/FeatureName:NetFx3', '/All', '/NoRestart' -NoNewWindow -Wait -PassThru
            Assert-Prereq 'netfx' '.NET Framework 3.5' $p.ExitCode
        }

        if ($need['vcredist']) {
            $p = Start-Process -FilePath (Join-Path $Prereqs 'vcredist_x86-2005sp1.exe') -ArgumentList '/q' -PassThru
            Wait-WithProgress $p 'Installing Visual C++ 2005 SP1 x86'
            Assert-Prereq 'vcredist' 'Visual C++ 2005 SP1 x86' $p.ExitCode
        }

        if ($need['directx']) {
            $dx = Join-Path $Root 'directx'
            [void](New-Item -ItemType Directory -Path $dx)
            $p = Start-Process -FilePath (Join-Path $Prereqs 'directx_Jun2010_redist.exe') -ArgumentList '/Q', ('/T:"{0}"' -f $dx) -Wait -PassThru
            if ($p.ExitCode -ne 0) { throw "DirectX extraction failed with exit code $($p.ExitCode)." }

            # Give antivirus time to release the extracted CABs.
            for ($attempt = 1; $attempt -le 3; $attempt++) {
                $p = Start-Process -FilePath (Join-Path $dx 'DXSETUP.exe') -ArgumentList '/silent' -PassThru
                Wait-WithProgress $p 'Installing DirectX June 2010'
                if ($p.ExitCode -in 0, 1641, 3010) { break }
                Start-Sleep -Seconds 5
            }
            Assert-Prereq 'directx' 'Managed DirectX' $p.ExitCode
        }
    }

    if ($need['decal']) {
        $msi = Join-Path $Prereqs 'Decal2983.msi'
        $msiLog = Join-Path $Root 'decal-msi.log'
        $p = Start-Process -FilePath 'msiexec.exe' -ArgumentList '/i', ('"{0}"' -f $msi), ('PORTALPATH="{0}"' -f $GameFolder), '/qb!', '/norestart', '/L*v', ('"{0}"' -f $msiLog) -PassThru
        Wait-WithProgress $p 'Installing Decal'
        Assert-Prereq 'decal' 'Decal' $p.ExitCode
        if (-not $DecalOnly) {
            # The MSI starts Decal Agent on a fresh install. Release its handles
            # before installing Virindi. The preflight rejects an existing agent.
            $session = (Get-Process -Id $PID).SessionId
            foreach ($agent in @(Get-Process -Name DenAgent -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $session })) {
                Stop-Process -InputObject $agent -ErrorAction SilentlyContinue
                [void]$agent.WaitForExit(5000)
            }
        }
    }
}

# ---- main -----------------------------------------------------------------
$id = [Security.Principal.WindowsIdentity]::GetCurrent()
if (-not (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run add-on setup from the Derptide launcher.'
}
if ($LogPath) { Start-Transcript -LiteralPath $LogPath | Out-Null }
if (-not $GameFolder -or -not (Test-Path -LiteralPath (Join-Path $GameFolder 'acclient.exe') -PathType Leaf)) {
    throw 'Install a Derptide world before running add-on setup.'
}
if (Get-Process -Name 'DenAgent', 'acclient' -ErrorAction SilentlyContinue) { exit 23 }

try {
    $status = @(Get-PrereqStatus)
    if ($DecalOnly) { $status = @($status | Where-Object { $_.Fix -in 'vc14', 'decal' }) }
    Show-PrereqStatus $status 'Prerequisites'
    Install-Prereqs $status

    $status = @(Get-PrereqStatus)
    if ($DecalOnly) { $status = @($status | Where-Object { $_.Fix -in 'vc14', 'decal' }) }
    $missing = @($status | Where-Object { -not $_.Ok })
    if ($missing.Count) { throw ('Still missing: ' + (($missing | ForEach-Object Name) -join ', ')) }
    if ($DecalOnly) { exit 0 }
    if (-not (Test-Path -LiteralPath $Updates -PathType Container)) { throw 'The Virindi payload is missing.' }
} catch {
    Write-Host $_.Exception.Message -ForegroundColor Red
    exit 21
}

# Step 2: choose plugins.
$selected = $All
if ($Components) {
    # Through the .cmd (powershell -File) "-Components vt,vvs" arrives as ONE string,
    # so split on commas/spaces here as well as taking a real array.
    $keys = @(($Components -join ',') -split '[,\s]+' | Where-Object { $_ } | ForEach-Object { $_.ToLower() })
    $known = @($All | ForEach-Object { $_.Key.ToLower() })
    $unknown = @($keys | Where-Object { $known -notcontains $_ })
    if ($unknown.Count) {
        Write-Host "Unknown component key(s): $($unknown -join ', ')" -ForegroundColor Red
        Write-Host "Valid keys: $($known -join ' ')"
        exit 1
    }
    $selected = @($All | Where-Object { $keys -contains $_.Key.ToLower() })
} elseif (-not $Yes) {
    for ($i = 0; $i -lt $All.Count; $i++) {
        $note = if ($All[$i].Key -eq 'vauf') { '  (installed unchecked in Decal)' } else { '' }
        Write-Host ('  {0,2}. {1}{2}' -f ($i + 1), $All[$i].Name, $note)
    }
    Write-Host ''
    Write-Host "Install directory: $InstallDir"
    $ans = Read-Host 'Press Enter to install all of them, or D to change directory'
    if ($ans -match '^[dD]$') {
        $InstallDir = Read-Host 'New install directory'
        [void](Read-Host 'Press Enter to install all of them')
    }
}

Write-Host "Installing $($selected.Count) of $($All.Count) plugins: $(($selected | ForEach-Object { $_.Key }) -join ' ')"

if (-not (Test-Path -LiteralPath $InstallDir)) { [void](New-Item -ItemType Directory -Path $InstallDir) }

if (Get-Process -Name 'DenAgent', 'acclient' -ErrorAction SilentlyContinue) { exit 23 }

# vgwget stand-in that the rewritten .bat files call.
$work = Join-Path ([IO.Path]::GetTempPath()) ('VirindiOffline_' + [Guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $work)
$localGet = Join-Path $work 'localget.cmd'
$ps = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
[IO.File]::WriteAllText($localGet,
    "@echo off`r`n`"$ps`" -NoProfile -ExecutionPolicy Bypass -File `"$ScriptPath`" -LocalGetName `"%~1`" -LocalGetDest `"%~2`"`r`n",
    [Text.Encoding]::ASCII)

$failed = @()
$num = 0
try {
    foreach ($c in $selected) {
        $num++
        $dir = Join-Path $InstallDir $c.Dir
        Write-Progress -Id 1 -Activity 'Installing Virindi plugins' -Status "$num of $($selected.Count): $($c.Name)" `
            -PercentComplete ([int](100 * ($num - 1) / $selected.Count))
        Write-Host ''
        Write-Host "[$num/$($selected.Count)] $($c.Name)" -ForegroundColor Cyan
        $existing = $null
        try { $existing = Get-ExistingInstallDir $c } catch { $existing = $null }
        if ($existing -and $existing -ne $dir.TrimEnd('\')) {
            # Like the original: an already-registered component is updated where it is.
            $dir = $existing
            Write-Host "Selected $($c.Name) for update (already installed at $dir)"
        } else {
            Write-Host "Selected $($c.Name) for install to $dir"
        }
        try {
            if (-not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Path $dir) }
            $tgz = Join-Path $Updates "$($c.Key).tar.gz"
            Write-Host "Reading local $($c.Key).tar.gz"
            $files = Expand-TarGz $tgz $dir

            foreach ($rel in ($files | Where-Object { $_ -match '\.reg$' })) {
                Write-Host "Updating registry with $rel"
                $regPath = Join-Path $dir $rel
                $text = [IO.File]::ReadAllText($regPath)
                # Same as the original's RunRegFile: split the path on '\' and append '\\' to
                # every piece, so the value ends with a trailing backslash
                # (C:\\Games\\VirindiPlugins\\VirindiTank\\).
                $instPath = (($dir.TrimEnd('\') -split '\\') | ForEach-Object { $_ + '\\' }) -join ''
                $text = $text.Replace('{INSTPATH}', $instPath)
                if ($c.Key -eq 'vauf') {
                    # Its update servers are gone, so enabled it only pops an update window
                    # in game that hangs until Cancel. Register it disabled.
                    $text = $text.Replace('"Enabled"=dword:00000001', '"Enabled"=dword:00000000')
                    Write-Host 'Registering it disabled (virindi.net is offline; it would only show a stuck update window).'
                }
                $tmpReg = Join-Path $work $rel
                [IO.File]::WriteAllText($tmpReg, $text, [Text.Encoding]::Unicode)
                # reg.exe prints "The operation completed successfully" to stderr, which
                # PowerShell would turn into an error, so go by the exit code instead.
                $regErr = Join-Path $work 'reg.err'
                $p = Start-Process -FilePath 'reg.exe' -ArgumentList 'import', "`"$tmpReg`"", '/reg:32' `
                    -Wait -PassThru -NoNewWindow -RedirectStandardError $regErr -RedirectStandardOutput (Join-Path $work 'reg.out')
                if ($p.ExitCode -ne 0) { throw "reg import failed for ${rel}: $([IO.File]::ReadAllText($regErr).Trim())" }
                if (-not $KeepScripts) { Remove-Item -LiteralPath $regPath -Force }
            }

            if ($c.Key -eq 'vauf') {
                # Decal 2.9.8.3's checkbox comes from HKCU\Software\Decal\<category>\{GUID}\Enabled
                # (missing = ticked); the HKLM Enabled from the .reg file is ignored for it. Write
                # 0 per user so the filter is installed but unchecked. An elevated run under UAC
                # uses the same account, so HKCU here is the user who'll run Decal.
                $k = "HKCU:\Software\Decal\NetworkFilters\$($c.Guid)"
                if (-not (Test-Path -LiteralPath $k)) { [void](New-Item -Path $k -Force) }
                Set-ItemProperty -LiteralPath $k -Name 'Enabled' -Value 0 -Type DWord
                Write-Host "  Unchecked in Decal Agent for $env:USERNAME ($k Enabled=0)"
            }

            foreach ($rel in ($files | Where-Object { $_ -match '\.bat$' })) {
                Write-Host "Running post-update $rel"
                $batPath = Join-Path $dir $rel
                $bat = [IO.File]::ReadAllText($batPath)
                # "vgwget http://www.virindi.net/plugins/updates/X.gz Dest" and "..\vgwget ..." -> local copy
                $bat = [Text.RegularExpressions.Regex]::Replace($bat,
                    '(?im)^([ \t]*)(?:\.\.\\)?vgwget[ \t]+https?://[^/\s]+/plugins/updates/(\S+)[ \t]+([^\r\n]+?)[ \t]*(?=\r?$)',
                    ('$1call "' + $localGet + '" "$2" "$3" || exit /b 97'))
                $runBat = Join-Path $dir ('_offline_' + $rel)
                [IO.File]::WriteAllText($runBat, $bat, [Text.Encoding]::Default)
                # PowerShell starts native programs in its own location (Set-Location), not
                # [Environment]::CurrentDirectory. Elevated runs start in System32, which
                # 32-bit cmd sees as SysWOW64, so without this the relative downloads in
                # the .bat files land in SysWOW64 instead of the plugin folder.
                Push-Location -LiteralPath $dir
                $oldCwd = [Environment]::CurrentDirectory
                [Environment]::CurrentDirectory = $dir
                # Batch-file stderr is informational here, not a failure.
                $oldEap = $ErrorActionPreference
                $ErrorActionPreference = 'Continue'
                try {
                    & $Cmd /d /c $runBat
                    if ($LASTEXITCODE -eq 97 -or ($LASTEXITCODE -ne 0 -and $c.Key -ne 'vvs')) {
                        throw "$rel failed with exit code $LASTEXITCODE."
                    }
                } finally {
                    [Environment]::CurrentDirectory = $oldCwd
                    Pop-Location
                    $ErrorActionPreference = $oldEap
                }
                Remove-Item -LiteralPath $runBat -Force
                if (-not $KeepScripts) { Remove-Item -LiteralPath $batPath -Force }
                Write-Host "$rel completed."
            }

            if ($c.Key -eq 'vvs') {
                $clsid = "$SoftwareKey\Classes\CLSID\$($c.Guid)\InprocServer32"
                $boot = Join-Path $dir 'VirindiViewServiceBootstrap.dll'
                # vvs.bat uses the bundled .NET 2 RegAsm. Decal 2.9.8 installs Decal.Interop.Core
                # only in the .NET 4 GAC (with a 2.9.x -> 2.9.8.3 policy), which .NET 2 can't
                # see, so it fails with RA0000. The 32-bit .NET 4 RegAsm resolves it.
                $regasm4 = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\RegAsm.exe'
                if (-not (Test-Path $clsid) -and (Test-Path -LiteralPath $boot) -and (Test-Path -LiteralPath $regasm4)) {
                    Write-Host 'Bundled RegAsm failed; registering with the .NET 4 RegAsm instead...'
                    $p = Start-Process -FilePath $regasm4 -ArgumentList "`"$boot`"", '/codebase', '/nologo' -Wait -PassThru -NoNewWindow
                    Write-Host "RegAsm exit code $($p.ExitCode)"
                }
                if (Test-Path $clsid) {
                    Write-Host "VirindiViewServiceBootstrap.dll registered: $((Get-ItemProperty $clsid).CodeBase)" -ForegroundColor Green
                } else {
                    throw 'VirindiViewServiceBootstrap.dll did not register.'
                }
            }
        } catch {
            Write-Host "Error: $($c.Name): $_" -ForegroundColor Red
            $failed += $c.Name
        }
    }

    # Not part of the original installer. Under Decal 2.9.8.3 (.NET 4) VVS can't find
    # Virindi Tank's DLL by module name, so VTank's icon shows as Windows' yellow "!".
    # This small Decal network filter preloads plugin DLLs that carry icons so it works.
    $fixSrc = Join-Path $Root 'iconfix\VirindiIconFix.dll'
    if (-not $NoIconFix -and (Test-Path -LiteralPath $fixSrc)) {
        $fixName = 'Virindi Tank Icon Fix (offline installer)'
        Write-Host ''
        Write-Host "[extra] $fixName" -ForegroundColor Cyan
        try {
            $fixDir = Join-Path $InstallDir 'VirindiTankIconFix'
            if (-not (Test-Path -LiteralPath $fixDir)) { [void](New-Item -ItemType Directory -Path $fixDir) }
            Copy-Item -LiteralPath $fixSrc -Destination $fixDir -Force
            Write-Host "Copied VirindiIconFix.dll to $fixDir"
            $fixReg = Join-Path $work 'iconfix.reg'
            [IO.File]::WriteAllText($fixReg, ("Windows Registry Editor Version 5.00`r`n`r`n" +
                "[HKEY_LOCAL_MACHINE\SOFTWARE\Decal\NetworkFilters\{BC36BF81-A52E-4E68-8BAC-9726115A241F}]`r`n" +
                "@=`"$fixName`"`r`n" +
                "`"Enabled`"=dword:00000001`r`n" +
                "`"Assembly`"=`"VirindiIconFix.dll`"`r`n" +
                "`"Path`"=`"$($fixDir.TrimEnd('\').Replace('\', '\\'))`"`r`n" +
                "`"Object`"=`"VirindiIconFix.FilterCore`"`r`n" +
                "`"Surrogate`"=`"{71A69713-6593-47EC-0002-0000000DECA1}`"`r`n"), [Text.Encoding]::Unicode)
            Write-Host 'Updating registry with iconfix.reg'
            $p = Start-Process -FilePath 'reg.exe' -ArgumentList 'import', "`"$fixReg`"", '/reg:32' `
                -Wait -PassThru -NoNewWindow -RedirectStandardError (Join-Path $work 'reg.err') -RedirectStandardOutput (Join-Path $work 'reg.out')
            if ($p.ExitCode -ne 0) { throw "reg import failed: $([IO.File]::ReadAllText((Join-Path $work 'reg.err')).Trim())" }
            Write-Host 'Registered. It writes VirindiIconFix.log next to its DLL each time Decal starts.'
        } catch {
            Write-Host "Error: ${fixName}: $_" -ForegroundColor Red
            $failed += $fixName
        }
    }
} finally {
    Write-Progress -Id 1 -Activity 'Installing Virindi plugins' -Completed
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ''
if ($failed.Count) {
    Write-Host ('Install finished with errors in: ' + ($failed -join ', ')) -ForegroundColor Red
    exit 1
}
Write-Host 'Install complete. You may close this program.'
