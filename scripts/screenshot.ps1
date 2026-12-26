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
            if ([string]::IsNullOrWhiteSpace($Out)) {
                $dir = Join-Path $repoRoot '.tmp/screenshots'
                New-Item -ItemType Directory -Force -Path $dir | Out-Null
                $outPath = Join-Path $dir ("shot-" + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + "." + $Format)
            } else {
                if ([IO.Path]::IsPathRooted($Out)) { $outPath = $Out }
                else { $outPath = [IO.Path]::GetFullPath((Join-Path (Get-Location).Path $Out)) }
                $parent = [IO.Path]::GetDirectoryName($outPath)
                if ($parent -and !(Test-Path -LiteralPath $parent)) {
                    New-Item -ItemType Directory -Force -Path $parent | Out-Null
                }
            }
            Move-Item -LiteralPath $img -Destination $outPath -Force
            & "$PSScriptRoot/complete-request.ps1" -Root $root -Id $id -Kind shot -Reply $reply
            return $outPath
        }
    }
    Start-Sleep -Milliseconds 40
}
throw "No screenshot received within ${TimeoutSeconds}s. Ensure the patched game is running ($id)."
