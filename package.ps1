param([string]$InnoCompiler)
$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
[xml]$project = Get-Content -LiteralPath (Join-Path $projectRoot 'SpotifyToGo\SpotifyToGo.csproj')
$version = [string]$project.Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Expected a three-part application version.' }
$stage = Join-Path $projectRoot "artifacts\package-stage\$version"
$portable = Join-Path $stage 'portable'
$publish = Join-Path $stage 'publish'
$releases = Join-Path $projectRoot 'artifacts\releases'
New-Item -ItemType Directory -Force $portable, $publish, $releases, (Join-Path $portable 'licenses') | Out-Null
& (Join-Path $projectRoot 'build.ps1') -Publish -Distribution -OutputDirectory $publish
Copy-Item -LiteralPath (Join-Path $publish 'SpotifyToGo.exe') -Destination $portable -Force
$friendGuide = Get-Content -LiteralPath (Join-Path $projectRoot 'packaging\README.txt') -Raw
[IO.File]::WriteAllText((Join-Path $portable 'README.txt'), $friendGuide.Replace('@VERSION@', $version), [Text.UTF8Encoding]::new($false))
Copy-Item -Path (Join-Path $projectRoot 'packaging\licenses\*') -Destination (Join-Path $portable 'licenses') -Force

# Ship the runtime's redistribution notices alongside the self-contained app.
$packages = Join-Path $projectRoot '.tools\packages'
$runtime = Get-ChildItem -LiteralPath (Join-Path $packages 'microsoft.netcore.app.runtime.win-x64') -Directory | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
$desktop = Get-ChildItem -LiteralPath (Join-Path $packages 'microsoft.windowsdesktop.app.runtime.win-x64') -Directory | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
Copy-Item -LiteralPath (Join-Path $runtime.FullName 'LICENSE.TXT') -Destination (Join-Path $portable 'licenses\dotnet-runtime-LICENSE.txt') -Force
Copy-Item -LiteralPath (Join-Path $runtime.FullName 'THIRD-PARTY-NOTICES.TXT') -Destination (Join-Path $portable 'licenses\dotnet-THIRD-PARTY-NOTICES.txt') -Force
Copy-Item -LiteralPath (Join-Path $desktop.FullName 'LICENSE') -Destination (Join-Path $portable 'licenses\windows-desktop-runtime-LICENSE.txt') -Force

$zip = Join-Path $releases "SpotifyToGo-$version-Portable-x64.zip"
# Archive an explicit file list so settings, logs, and build files cannot leak in.
Compress-Archive -LiteralPath @((Join-Path $portable 'SpotifyToGo.exe'), (Join-Path $portable 'README.txt'), (Join-Path $portable 'licenses')) -DestinationPath $zip -CompressionLevel Optimal -Force
if (-not $InnoCompiler) { $InnoCompiler = Join-Path $projectRoot '.tools\inno\ISCC.exe' }
if (-not (Test-Path -LiteralPath $InnoCompiler)) { throw "Portable ZIP built. Provide -InnoCompiler with an Inno Setup 7 ISCC.exe path to build Setup." }
& $InnoCompiler "/DAppVersion=$version" "/DPackageSource=$portable" "/DReleaseDir=$releases" (Join-Path $projectRoot 'packaging\SpotifyToGo.iss')
if ($LASTEXITCODE -ne 0) { throw "Installer compilation failed (exit $LASTEXITCODE)" }
$setup = Join-Path $releases "SpotifyToGo-$version-Setup-x64.exe"
$hashes = foreach ($file in @($setup, $zip)) {
    $hash = Get-FileHash -LiteralPath $file -Algorithm SHA256
    '{0}  {1}' -f $hash.Hash.ToLowerInvariant(), [IO.Path]::GetFileName($file)
}
$hashes | Set-Content -LiteralPath (Join-Path $releases "SpotifyToGo-$version-SHA256.txt") -Encoding ASCII
Get-Item -LiteralPath $setup, $zip | Select-Object Name, Length, FullName
