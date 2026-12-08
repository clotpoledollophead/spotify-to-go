param([switch]$FullVisual)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'build.ps1')
$outputFolder = Join-Path $PSScriptRoot 'artifacts\verification'
New-Item -ItemType Directory -Force $outputFolder | Out-Null
$exe = Join-Path $PSScriptRoot 'SpotifyToGo\bin\Release\net10.0-windows10.0.19041.0\SpotifyToGo.exe'
$env:DOTNET_ROOT = Join-Path $PSScriptRoot '.tools\dotnet'
$outputFile = Join-Path $outputFolder 'tests.json'
$testMode = if ($FullVisual) { '--self-test' } else { '--core-tests' }
$process = Start-Process -FilePath $exe -ArgumentList @($testMode, '--output', ('"' + $outputFile + '"')) -WindowStyle Hidden -Wait -PassThru
if ($process.ExitCode -ne 0) {
    if (Test-Path $outputFile) { Get-Content -LiteralPath $outputFile }
    throw "Self-tests failed (exit $($process.ExitCode))"
}
Get-Content -LiteralPath $outputFile
