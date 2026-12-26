#requires -Version 5.1
[CmdletBinding(DefaultParameterSetName='Delta')]
param(
    [ValidateRange(0, 64)][int]$Radius = 0,
    [string]$Game = '',
    [int]$TimeoutSeconds = 5,
    [Parameter(ParameterSetName='Delta')][switch]$Delta,
    [Parameter(ParameterSetName='Full')][switch]$Full,
    [Parameter(ParameterSetName='X',Mandatory)][int]$SliceX,
    [Parameter(ParameterSetName='Y',Mandatory)][int]$SliceY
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
$cache = Join-Path $repoRoot '.tmp/map-revision.txt'
if ($Full) { $payload += ' full' }
if ($PSBoundParameters.ContainsKey('SliceX')) { $payload += " x=$SliceX" }
if ($PSBoundParameters.ContainsKey('SliceY')) { $payload += " y=$SliceY" }
if ($Delta -and (Test-Path -LiteralPath $cache)) {
    $revision = Get-Content -LiteralPath $cache -Raw -ErrorAction SilentlyContinue
    if ($revision -match '^[a-f0-9]{12}$') { $payload += " delta=$revision" }
}
[IO.File]::WriteAllText($file, $payload)
[IO.File]::Move($file, $req)
$timer = [Diagnostics.Stopwatch]::StartNew()
while ($timer.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
    if (Test-Path -LiteralPath $result) {
        $text = [IO.File]::ReadAllText($result, [Text.Encoding]::UTF8)
        if ($text) {
            if ($text -match '^scene: [^\r\n]* rev=([a-f0-9]{12})\r?\n') {
                $token = $Matches[1]
                try {
                    [IO.Directory]::CreateDirectory((Split-Path $cache)) | Out-Null
                    [IO.File]::WriteAllText($cache, $token)
                } catch { Write-Warning 'Revision cache unavailable. Next observation may be a full map.' }
            }
            & "$PSScriptRoot/complete-request.ps1" -Root $root -Id $id -Kind obs -Reply $text
            return $text
        }
    }
    Start-Sleep -Milliseconds 40
}
throw "No observation received within ${TimeoutSeconds}s. Ensure the patched game is running and active ($id)."
