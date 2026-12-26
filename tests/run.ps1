param([string]$Game = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if (!$Game) { $Game = Get-Content -LiteralPath "$root/.tmp/current.txt" -Encoding UTF8 }
$dest = Join-Path $Game 'Sausage_Data/Managed'
$testDir = Join-Path $root '.tmp/tests'
New-Item -ItemType Directory -Force -Path $testDir | Out-Null
& "$root/scripts/compile.ps1" -Managed $dest -OutputPath "$testDir\RollInput.dll"
$exe = Join-Path $testDir 'InputTests.exe'
& "$env:windir\Microsoft.NET\Framework\v3.5\csc.exe" /nologo "/out:$exe" "/r:$testDir\RollInput.dll" "$PSScriptRoot\InputTests.cs"
if ($LASTEXITCODE) { throw 'Test compilation failed' }
& $exe
if ($LASTEXITCODE) { throw 'Tests failed' }

# Protocol files belong to the script caller. Never run cleanup tests in the game directory.
$id = [guid]::NewGuid().ToString('N')
$other = [guid]::NewGuid().ToString('N')
$request = Join-Path $testDir "$id.request"
$result = Join-Path $testDir "$id.result"
$neighbor = Join-Path $testDir "$other.result"
$cleanup = Join-Path $root 'scripts/complete-request.ps1'
Set-Content -LiteralPath $request -Value "$id LL"
Set-Content -LiteralPath $neighbor -Value 'other'
Set-Content -LiteralPath $result -Value 'timeout 1 undo 1'
& $cleanup -Root $testDir -Id $id -Kind move -Reply (Get-Content -LiteralPath $result)
if (!(Test-Path $request) -or !(Test-Path $result)) { throw 'Lost timeout diagnostics' }
Write-Output 'PASS timeout retains diagnostics'
Set-Content -LiteralPath $result -Value 'blocked 2 undo 1'
& $cleanup -Root $testDir -Id $id -Kind move -Reply (Get-Content -LiteralPath $result)
if ((Test-Path $request) -or (Test-Path $result) -or !(Test-Path $neighbor)) { throw 'Wrong files cleaned' }
Write-Output 'PASS blocked move cleans only its own pair'
