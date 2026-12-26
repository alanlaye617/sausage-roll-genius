param(
    [Parameter(Mandatory)][string]$Managed,
    [Parameter(Mandatory)][string]$OutputPath
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
& "$env:windir\Microsoft.NET\Framework\v3.5\csc.exe" /nologo /target:library "/out:$OutputPath" `
    "/r:$Managed\UnityEngine.CoreModule.dll" "/r:$Managed\UnityEngine.InputModule.dll" `
    "/r:$Managed\UnityEngine.ScreenCaptureModule.dll" "/r:$Managed\UnityEngine.ImageConversionModule.dll" `
    "$repoRoot\src\RollInput.cs" "$repoRoot\src\Observe.cs" "$repoRoot\src\MapView.cs" "$repoRoot\src\Screenshot.cs"
if ($LASTEXITCODE) { throw 'Compilation failed' }
