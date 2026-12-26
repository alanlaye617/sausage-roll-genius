#requires -Version 5.1
param(
    [ValidateRange(0, 64)][int]$Radius = 0,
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
$id = [guid]::NewGuid().ToString('N')
$file = Join-Path $root "$id.obs.pending"
$req = Join-Path $root "$id.obs.req"
$result = Join-Path $root "$id.obs"
$payload = if ($Radius -gt 0) { "$id radius=$Radius" } else { $id }
[IO.File]::WriteAllText($file, $payload)
[IO.File]::Move($file, $req)
$timer = [Diagnostics.Stopwatch]::StartNew()
while ($timer.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
    if (Test-Path -LiteralPath $result) {
        $text = [IO.File]::ReadAllText($result, [Text.Encoding]::UTF8)
        if ($text) {
            & "$PSScriptRoot/complete-request.ps1" -Root $root -Id $id -Kind obs -Reply $text
            return $text
        }
    }
    Start-Sleep -Milliseconds 40
}
throw "No observation received within ${TimeoutSeconds}s. Ensure the patched game is running and active ($id)."
