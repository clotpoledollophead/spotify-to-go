param([switch]$Publish, [string]$OutputDirectory, [switch]$Distribution)
$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
$localSdk = Join-Path $projectRoot '.tools\dotnet\dotnet.exe'
$dotnet = if (Test-Path $localSdk) { $localSdk } else { (Get-Command dotnet -ErrorAction Stop).Source }
$env:DOTNET_CLI_HOME = Join-Path $projectRoot '.tools\cli'
$env:NUGET_PACKAGES = Join-Path $projectRoot '.tools\packages'
$project = Join-Path $projectRoot 'SpotifyToGo\SpotifyToGo.csproj'
if ($Publish) {
    $publishDirectory = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $projectRoot 'artifacts\app' }
    $publishArguments = @('publish', $project, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true', '-o', $publishDirectory)
    if ($Distribution) { $publishArguments += @('-p:DebugType=None', '-p:DebugSymbols=false') }
    & $dotnet @publishArguments
} else {
    & $dotnet build $project -c Release
}
if ($LASTEXITCODE -ne 0) { throw "Build failed (exit $LASTEXITCODE)" }
