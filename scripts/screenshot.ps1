#requires -Version 5.1
param(
    [string]$Out = '',
    [ValidateSet('png', 'jpg')]
    [string]$Format = 'png',
    [string]$Game = '',
    [int]$TimeoutSeconds = 5
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$dir = Join-Path $repoRoot 'screenshots'
$automatic = [string]::IsNullOrWhiteSpace($Out)
$shotPattern = '^shot-[0-9]{8}-[0-9]{6}-[0-9]{3}\.(png|jpg)$'
if ([string]::IsNullOrWhiteSpace($Game)) {
    $Game = Get-Content -LiteralPath (Join-Path $repoRoot '.tmp/current.txt') -Encoding UTF8
}
$root = Join-Path $Game 'Sausage_Data/RollInput'
if (!(Test-Path -LiteralPath $root)) { throw 'Start the patched copy first.' }

if ($Out -and !$PSBoundParameters.ContainsKey('Format')) {
    $ext = [IO.Path]::GetExtension($Out).ToLowerInvariant()
    if ($ext -eq '.jpg' -or $ext -eq '.jpeg') { $Format = 'jpg' }
}

$id = [guid]::NewGuid().ToString('N')
$pending = Join-Path $root "$id.shot.pending"
$req = Join-Path $root "$id.shot.req"
$result = Join-Path $root "$id.shot"
$img = Join-Path $root "$id.shot.img"
[IO.File]::WriteAllText($pending, $Format)
[IO.File]::Move($pending, $req)

$timer = [Diagnostics.Stopwatch]::StartNew()
while ($timer.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
    if (Test-Path -LiteralPath $result) {
        $reply = [IO.File]::ReadAllText($result, [Text.Encoding]::UTF8).Trim()
        if ($reply) {
            if (!$reply.StartsWith('ok ')) { throw "Screenshot failed: $reply" }
            if (!(Test-Path -LiteralPath $img)) { throw "Screenshot image missing after ok receipt ($id)." }
            if ($automatic) {
                New-Item -ItemType Directory -Force -Path $dir | Out-Null
                do {
                    $outPath = Join-Path $dir ("shot-" + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + "." + $Format)
                } while (Test-Path -LiteralPath $outPath)
            } else {
                if ([IO.Path]::IsPathRooted($Out)) { $outPath = $Out }
                else { $outPath = [IO.Path]::GetFullPath((Join-Path (Get-Location).Path $Out)) }
                $parent = [IO.Path]::GetDirectoryName($outPath)
                if ($parent -and !(Test-Path -LiteralPath $parent)) {
                    New-Item -ItemType Directory -Force -Path $parent | Out-Null
                }
                # Protect explicit outputs even when they copy the automatic naming scheme.
                if ([IO.Path]::GetFileName($outPath) -match $shotPattern -and
                    [IO.Path]::GetFullPath($parent) -eq $dir -and
                    !(Test-Path -LiteralPath "$outPath.keep")) {
                    [IO.File]::WriteAllText("$outPath.keep", 'Explicit -Out')
                }
            }
            Move-Item -LiteralPath $img -Destination $outPath -Force:(!$automatic)
            & "$PSScriptRoot/complete-request.ps1" -Root $root -Id $id -Kind shot -Reply $reply
            if ($automatic) {
                try {
                    if ((Get-Item -LiteralPath $dir).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                        throw 'Skipping cleanup in a linked screenshot directory.'
                    }
                    # Keep this capture plus the nine newest other automatic captures.
                    $expired = Get-ChildItem -LiteralPath $dir -File | Where-Object {
                        $_.Name -match $shotPattern -and $_.FullName -ne $outPath -and
                        !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -and
                        !(Test-Path -LiteralPath "$($_.FullName).keep")
                    } | Sort-Object Name -Descending | Select-Object -Skip 9
                    foreach ($old in $expired) {
                        Remove-Item -LiteralPath $old.FullName -ErrorAction Stop
                    }
                } catch {
                    Write-Warning "Screenshot saved, but cleanup failed: $_"
                }
            }
            return $outPath
        }
    }
    Start-Sleep -Milliseconds 40
}
throw "No screenshot received within ${TimeoutSeconds}s. Ensure the patched game is running ($id)."
