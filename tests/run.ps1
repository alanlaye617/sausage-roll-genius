$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dest = Join-Path (Get-Content -LiteralPath "$root/.tmp/current.txt" -Encoding UTF8) 'Sausage_Data/Managed'
$testDir = Join-Path $root '.tmp/tests'
New-Item -ItemType Directory -Force -Path $testDir | Out-Null
Copy-Item -LiteralPath (Join-Path $dest 'RollInput.dll') -Destination (Join-Path $testDir 'RollInput.dll') -Force
$exe = Join-Path $testDir 'InputTests.exe'
& "$env:windir\Microsoft.NET\Framework\v3.5\csc.exe" /nologo "/out:$exe" "/r:$testDir\RollInput.dll" "$PSScriptRoot\InputTests.cs"
if ($LASTEXITCODE) { throw 'Test compilation failed' }
& $exe
if ($LASTEXITCODE) { throw 'Tests failed' }
