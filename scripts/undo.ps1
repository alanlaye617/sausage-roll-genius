#requires -Version 5.1
param(
    [ValidateRange(1, 128)][int]$Count = 1,
    [string]$Game = '',
    [switch]$Observe
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Game)) {
    $Game = Get-Content -LiteralPath (Join-Path $repoRoot '.tmp/current.txt') -Encoding UTF8
}
$root = Join-Path $Game 'Sausage_Data/RollInput'
if (!(Test-Path -LiteralPath $root)) { throw 'Start the patched copy first.' }
$id = [guid]::NewGuid().ToString('N')
$file = Join-Path $root "$id.cmd.pending"
$req = Join-Path $root "$id.cmd.req"
$result = Join-Path $root "$id.cmd"
[IO.File]::WriteAllText($file, "undo $Count")
[IO.File]::Move($file, $req)
$timer = [Diagnostics.Stopwatch]::StartNew()
while ($timer.Elapsed.TotalSeconds -lt 5) {
    if (Test-Path -LiteralPath $result) {
        $line = [IO.File]::ReadAllText($result, [Text.Encoding]::UTF8)
        if ($line) {
            & "$PSScriptRoot/complete-request.ps1" -Root $root -Id $id -Kind cmd -Reply $line
            Write-Output $line
            if ($Observe) { & "$PSScriptRoot/observe.ps1" -Game $Game -Delta }
            return
        }
    }
    Start-Sleep -Milliseconds 40
}
throw "No undo receipt within 5s. Ensure the patched game is running ($id)."
