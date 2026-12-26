#requires -Version 5.1
param(
    [Parameter(Mandatory)][ValidatePattern('\A[UDLRudlr]{1,128}\z')][string]$Moves,
    [string]$Game = '',
    [switch]$Observe,
    [switch]$Map
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Game)) {
    $Game = Get-Content -LiteralPath (Join-Path $repoRoot '.tmp/current.txt') -Encoding UTF8
}
$root = Join-Path $Game 'Sausage_Data/RollInput'
if (!(Test-Path -LiteralPath $root)) { throw 'Start the patched copy first.' }
$id = [guid]::NewGuid().ToString('N')
$file = Join-Path $root "$id.pending"
$inbox = Join-Path $root 'move.txt'
$result = Join-Path $root "$id.result"
[IO.File]::WriteAllText($file, "$id " + $Moves.ToUpperInvariant())
[IO.File]::Move($file, $inbox)
$timer = [Diagnostics.Stopwatch]::StartNew()
while ($timer.Elapsed.TotalSeconds -lt (5 + 6 * $Moves.Length)) {
    if (Test-Path -LiteralPath $result) {
        $line = [IO.File]::ReadAllText($result, [Text.Encoding]::UTF8)
        if ($line) {
            & "$PSScriptRoot/complete-request.ps1" -Root $root -Id $id -Kind move -Reply $line
            Write-Output $line
            if ($Observe -or $Map) { & "$PSScriptRoot/observe.ps1" -Game $Game -Delta:(!$Map) }
            return
        }
    }
    if ($timer.Elapsed.TotalSeconds -gt 4 -and !(Test-Path -LiteralPath "$root/$id.request")) {
        throw "No input poll. Request expired ($id)."
    }
    Start-Sleep -Milliseconds 50
}
throw "No receipt. Check the game before retrying ($id)."
