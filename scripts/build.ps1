#requires -Version 5.1
param(
    [string]$Game = '',
    [switch]$Copy,
    [switch]$Restore
)
$ErrorActionPreference = 'Stop'
if ($Copy -and $Restore) { throw 'Cannot combine -Copy and -Restore.' }
$repoRoot = Split-Path -Parent $PSScriptRoot

function Resolve-SteamGameDir {
    $seenRoots = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    $steamRoots = New-Object System.Collections.Generic.List[string]
    foreach ($entry in @(
        @{ Key = 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam'; Value = 'InstallPath' },
        @{ Key = 'HKLM:\SOFTWARE\Valve\Steam'; Value = 'InstallPath' },
        @{ Key = 'HKCU:\Software\Valve\Steam'; Value = 'SteamPath' }
    )) {
        if (Test-Path $entry.Key) {
            $val = (Get-ItemProperty -LiteralPath $entry.Key -Name $entry.Value -ErrorAction SilentlyContinue).($entry.Value)
            if ($val) {
                $norm = [IO.Path]::GetFullPath($val)
                if ($seenRoots.Add($norm)) { $steamRoots.Add($norm) }
            }
        }
    }

    $seenLibs = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    $libraries = New-Object System.Collections.Generic.List[string]
    foreach ($root in $steamRoots) {
        if ($seenLibs.Add($root)) { $libraries.Add($root) }
        $vdf = Join-Path $root 'steamapps/libraryfolders.vdf'
        if (Test-Path -LiteralPath $vdf) {
            foreach ($line in (Get-Content -LiteralPath $vdf -Encoding UTF8)) {
                if ($line -match '"path"\s+"([^"]+)"' -or $line -match '^\s*"\d+"\s+"([A-Za-z]:[^"]+)"') {
                    $lib = [IO.Path]::GetFullPath(($Matches[1] -replace '\\\\', '\'))
                    if ($seenLibs.Add($lib)) { $libraries.Add($lib) }
                }
            }
        }
    }

    foreach ($lib in $libraries) {
        $manifest = Join-Path $lib 'steamapps/appmanifest_353540.acf'
        if (Test-Path -LiteralPath $manifest) {
            $text = Get-Content -LiteralPath $manifest -Raw -Encoding UTF8
            if ($text -match '"installdir"\s+"([^"]+)"') {
                $candidate = Join-Path (Join-Path $lib 'steamapps/common') $Matches[1]
                if (Test-Path -LiteralPath (Join-Path $candidate 'Sausage_Data/Managed/Assembly-CSharp.dll')) {
                    return $candidate
                }
            }
        }
        $fallback = Join-Path $lib "steamapps/common/Stephen's Sausage Roll"
        if (Test-Path -LiteralPath (Join-Path $fallback 'Sausage_Data/Managed/Assembly-CSharp.dll')) {
            return $fallback
        }
    }
    throw "Could not auto-detect Stephen's Sausage Roll in Steam libraries. Pass -Game '<path>' explicitly."
}

if ([string]::IsNullOrWhiteSpace($Game)) {
    $Game = Resolve-SteamGameDir
}

$expectedHash = '8297E266580C528276F7CBD6174F8154EA2571FA89B6BF07B18F0696894F6EC7'
# The injected assembly is reproducible. Add a reviewed hash when changing hooks.
$patchedHash = '5CFEFC7356542FACFFF191BE551E037E89DC96933517B4E0F5A10345A3FCCB8B'
$managed = Join-Path $Game 'Sausage_Data/Managed'
$original = Join-Path $managed 'Assembly-CSharp.dll'
$backup = Join-Path $managed 'Assembly-CSharp.dll.orig'
if (!(Test-Path -LiteralPath $original)) {
    throw "Assembly-CSharp.dll not found under $managed"
}

if (!$Copy) {
    $running = Get-Process -Name Sausage -ErrorAction SilentlyContinue
    if ($running) {
        throw 'Close Sausage.exe before modifying or restoring the installed game.'
    }
}

$originalHash = (Get-FileHash -LiteralPath $original).Hash
if ($originalHash -notin @($expectedHash, $patchedHash)) {
    throw 'Unknown installed Assembly-CSharp.dll. Refusing to overwrite a game update or another mod.'
}

if ($Restore) {
    if (!(Test-Path -LiteralPath $backup)) {
        throw "Original backup not found: $backup"
    }
    if ((Get-FileHash -LiteralPath $backup).Hash -ne $expectedHash) {
        throw 'Backup Assembly-CSharp.dll.orig checksum mismatch. Aborting restore.'
    }
    $trashDir = Join-Path $repoRoot ('.trash/steam-restore-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
    New-Item -ItemType Directory -Force -Path $trashDir | Out-Null
    Copy-Item -LiteralPath $backup -Destination $original -Force
    Move-Item -LiteralPath $backup -Destination (Join-Path $trashDir 'Assembly-CSharp.dll.orig') -Force
    $installedMod = Join-Path $managed 'RollInput.dll'
    if (Test-Path -LiteralPath $installedMod) {
        Move-Item -LiteralPath $installedMod -Destination (Join-Path $trashDir 'RollInput.dll') -Force
    }
    Write-Output "Restored original Assembly-CSharp.dll in $Game (removed mod files archived to $trashDir)"
    return
}

if ($originalHash -eq $expectedHash) {
    $sourceAssembly = $original
    if (!$Copy) {
        if (!(Test-Path -LiteralPath $backup) -or (Get-FileHash -LiteralPath $backup).Hash -ne $expectedHash) {
            Copy-Item -LiteralPath $original -Destination $backup -Force
        }
    }
} elseif ((Test-Path -LiteralPath $backup) -and (Get-FileHash -LiteralPath $backup).Hash -eq $expectedHash) {
    $sourceAssembly = $backup
} else {
    throw 'Unsupported Assembly-CSharp.dll. Check input hooks before updating the hash.'
}

$tmp = Join-Path $repoRoot '.tmp'
New-Item -ItemType Directory -Force $tmp | Out-Null
$zip = Join-Path $tmp 'cecil.zip'
if (!(Test-Path $zip)) {
    Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/mono.cecil/0.11.5/mono.cecil.0.11.5.nupkg' -OutFile $zip
}
if ((Get-FileHash $zip).Hash -ne '9CF1706F35B4F209C28DA7417608BED7A307621B0F0179C52258AF78BC4668D0') {
    throw 'Mono.Cecil package checksum mismatch'
}
$cecil = Join-Path $tmp 'cecil/lib/netstandard2.0/Mono.Cecil.dll'
if (!(Test-Path $cecil)) { Expand-Archive $zip (Join-Path $tmp 'cecil') }
Add-Type -Path $cecil

$stage = Join-Path $tmp 'build-stage'
New-Item -ItemType Directory -Force $stage | Out-Null
$modStage = Join-Path $stage 'RollInput.dll'
$patchedStage = Join-Path $stage 'Assembly-CSharp.dll'

& "$PSScriptRoot/compile.ps1" -Managed $managed -OutputPath $modStage

$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($sourceAssembly)
$bridge = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($modStage)
try {
    $module = $assembly.MainModule
    function Get-BridgeMethod([string]$name) {
        $method = $bridge.MainModule.GetType('RollInput.Bridge').Methods | Where-Object Name -eq $name
        $module.ImportReference($method)
    }
    function Add-EntryHook($type, $method, $hook, [switch]$PassThis) {
        $target = $module.GetType($type).Methods | Where-Object Name -eq $method
        $il = $target.Body.GetILProcessor()
        $first = $target.Body.Instructions[0]
        if ($PassThis) {
            $il.InsertBefore($first, $il.Create([Mono.Cecil.Cil.OpCodes]::Ldarg_0))
        }
        $il.InsertBefore($first, $il.Create([Mono.Cecil.Cil.OpCodes]::Call, (Get-BridgeMethod $hook)))
    }
    Add-EntryHook TitleScreen Start Start
    Add-EntryHook TitleScreen Update TickTitle
    Add-EntryHook Game Start Start
    Add-EntryHook Game Update Tick -PassThis
    Add-EntryHook Game OnDestroy Stop
    $gameType = $module.GetType('Game')
    $inputMethod = $gameType.Methods | Where-Object Name -eq 'DoPlayerInput'
    $failed = $gameType.Fields | Where-Object Name -eq 'lastinputifunsuccessful'
    $poll = $inputMethod.Body.Instructions | Where-Object { $_.Operand.Name -eq 'Playerinputstring' }
    $il = $inputMethod.Body.GetILProcessor()
    $store = $poll.Next
    $il.InsertBefore($store, $il.Create([Mono.Cecil.Cil.OpCodes]::Ldarg_0))
    $il.InsertBefore($store, $il.Create([Mono.Cecil.Cil.OpCodes]::Ldfld, $failed))
    $il.InsertBefore($store, $il.Create([Mono.Cecil.Cil.OpCodes]::Call, (Get-BridgeMethod Filter)))
    $assembly.Write($patchedStage)
} finally {
    $assembly.Dispose()
    $bridge.Dispose()
}

if ((Get-FileHash -LiteralPath $patchedStage).Hash -ne $patchedHash) {
    throw 'Unexpected hook assembly. Review the injection before changing the pinned hash.'
}
if ($Copy) {
    $targetGame = Join-Path $tmp ('game-' + [guid]::NewGuid().ToString('N'))
    Copy-Item -LiteralPath $Game -Destination $targetGame -Recurse
    $dest = Join-Path $targetGame 'Sausage_Data/Managed'
} else {
    $targetGame = $Game
    $dest = $managed
    if ((Get-FileHash -LiteralPath $original).Hash -ne $originalHash) {
        throw 'Assembly-CSharp.dll changed during build. Aborting install.'
    }
}

Copy-Item -LiteralPath $modStage -Destination (Join-Path $dest 'RollInput.dll') -Force
Copy-Item -LiteralPath $patchedStage -Destination (Join-Path $dest 'Assembly-CSharp.dll') -Force
Set-Content -LiteralPath "$tmp/current.txt" -Value $targetGame -Encoding UTF8
Write-Output $targetGame
