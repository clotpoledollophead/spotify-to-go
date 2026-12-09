param([string]$Version)
$ErrorActionPreference = 'Stop'
$workspace = [IO.Path]::GetFullPath($PSScriptRoot)
if (-not $Version) { [xml]$project = Get-Content -LiteralPath (Join-Path $workspace 'SpotifyToGo\SpotifyToGo.csproj'); $Version = [string]$project.Project.PropertyGroup.Version }
$releases = Join-Path $workspace 'artifacts\releases'
$setup = Join-Path $releases "SpotifyToGo-$Version-Setup-x64.exe"
$zip = Join-Path $releases "SpotifyToGo-$Version-Portable-x64.zip"
$testRoot = Join-Path $workspace ('artifacts\package-verification\' + [guid]::NewGuid().ToString('N'))
$installDirectory = [IO.Path]::GetFullPath((Join-Path $testRoot 'installed'))
if (-not $installDirectory.StartsWith($workspace + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Test installation must remain in this workspace.' }
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{98B0DC16-3172-42DE-B683-307FE5046341}_is1'
if (Test-Path -LiteralPath $uninstallKey) { throw 'An installed copy already exists; refusing to overwrite it during a packaging test.' }
New-Item -ItemType Directory -Force $testRoot | Out-Null
$checks = [Collections.Generic.List[string]]::new()

# Validate the archive contents against the deliberately small release manifest.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    $names = @($archive.Entries | Where-Object { $_.Name } | ForEach-Object { $_.FullName.Replace('\', '/') })
    foreach ($name in $names) {
        if ($name -notin @('SpotifyToGo.exe', 'README.txt') -and $name -notmatch '^licenses/[A-Za-z0-9_.-]+$') { throw "Unexpected private or development file in portable archive: $name" }
    }
    if ('SpotifyToGo.exe' -notin $names -or 'README.txt' -notin $names) { throw 'Portable archive is missing required files.' }
    $checks.Add('Portable archive contains only the app, guide, and third-party licenses')
} finally { $archive.Dispose() }

$portableDirectory = Join-Path $testRoot 'portable'
Expand-Archive -LiteralPath $zip -DestinationPath $portableDirectory
function Run-CoreCheck([string]$AppExe, [string]$ResultPath) {
    $process = Start-Process -FilePath $AppExe -ArgumentList @('--core-tests', '--output', ('"' + $ResultPath + '"')) -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0) { throw "Packaged runtime check failed (exit $($process.ExitCode)): $ResultPath" }
    $result = Get-Content -LiteralPath $ResultPath -Raw | ConvertFrom-Json
    if ($result.Passed -lt 57) { throw 'Expected all core checks to pass.' }
}
Run-CoreCheck (Join-Path $portableDirectory 'SpotifyToGo.exe') (Join-Path $testRoot 'portable-tests.json')
$checks.Add('Extracted portable app runs and passes 57 core checks without a .NET install')

$developerApp = Join-Path $workspace 'artifacts\app\SpotifyToGo.exe'
$running = @(Get-Process SpotifyToGo -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $developerApp })
$installStarted = $false
try {
    $running | Stop-Process
    $running | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue
    $installStarted = $true
    $install = Start-Process -FilePath $setup -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', '/NOICONS', ('/DIR="' + $installDirectory + '"'), ('/LOG="' + (Join-Path $testRoot 'install.log') + '"')) -WindowStyle Hidden -Wait -PassThru
    if ($install.ExitCode -ne 0) { throw "Installer failed (exit $($install.ExitCode))" }
    $installedApp = Join-Path $installDirectory 'SpotifyToGo.exe'
    if (-not (Test-Path -LiteralPath $installedApp)) { throw 'Installer did not produce the app.' }
    if ((Get-FileHash -LiteralPath $installedApp -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath (Join-Path $portableDirectory 'SpotifyToGo.exe') -Algorithm SHA256).Hash) { throw 'Installer and portable payloads differ.' }
    $checks.Add('Installer and portable app payloads are identical')
    if (-not (Test-Path -LiteralPath $uninstallKey)) { throw 'Installer did not register its uninstaller.' }
    $checks.Add('Per-user installer installs and registers its uninstaller')
    Run-CoreCheck $installedApp (Join-Path $testRoot 'installed-tests.json')
    $checks.Add('Installed self-contained app passes 57 core checks')
} finally {
    if ($installStarted) {
        $uninstaller = Join-Path $installDirectory 'unins000.exe'
        if (Test-Path -LiteralPath $uninstaller) {
            $uninstall = Start-Process -FilePath $uninstaller -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', ('/LOG="' + (Join-Path $testRoot 'uninstall.log') + '"')) -WindowStyle Hidden -Wait -PassThru
            if ($uninstall.ExitCode -ne 0) { Write-Warning "Test uninstaller returned $($uninstall.ExitCode)." }
        }
    }
    if ($running.Count -gt 0) { Start-Process -FilePath $developerApp | Out-Null }
}
if ((Test-Path -LiteralPath (Join-Path $installDirectory 'SpotifyToGo.exe')) -or (Test-Path -LiteralPath $uninstallKey)) { throw 'Uninstaller left the installed app or registry entry behind.' }
$checks.Add('Uninstaller removes the installed app and its registration')
$report = [ordered]@{ Passed = $checks.Count; Checks = @($checks); EvidenceDirectory = $testRoot }
$report | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $releases "SpotifyToGo-$Version-package-verification.json") -Encoding UTF8
$report | ConvertTo-Json -Depth 4
