[CmdletBinding()]
param([switch]$SelfContained, [string]$OutputFolder)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Path $PSScriptRoot -Parent
$project = Join-Path $root 'src\GlazeStatus\GlazeStatus.csproj'
if (!$OutputFolder) {
    $OutputFolder = if ($SelfContained) { 'artifacts\standalone' } else { 'dist' }
}
$dest = Join-Path $root $OutputFolder
$options = @(
    'publish', $project, '-c', 'Release', '-r', 'win-x64', '-o', $dest,
    '-p:PublishSingleFile=true', '-p:DebugType=None', '-p:DebugSymbols=false'
)
if ($SelfContained) {
    $options += @('--self-contained', 'true', '-p:IncludeNativeLibrariesForSelfExtract=true',
                  '-p:EnableCompressionInSingleFile=true', '-p:GlazeReducePackage=true')
} else {
    $options += '--no-self-contained'
}
& dotnet @options
if ($LASTEXITCODE -ne 0) { throw "Publish failed ($LASTEXITCODE)." }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Start-with-GlazeWM.cmd') -Destination $dest -Force
Get-Item -LiteralPath (Join-Path $dest 'GlazeStatus.exe') | Select-Object FullName, Length
