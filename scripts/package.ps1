#requires -Version 7.2
[CmdletBinding()]
param([string]$Tag)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Get-RuntimeNotices([string]$Project) {
    # Include licenses from the runtime packs that were actually bundled.
    $runtime = Get-Content -Raw "$project\bin\Release\net8.0-windows\win-x64\GlazeStatus.runtimeconfig.json" |
        ConvertFrom-Json
    $assets = Get-Content -Raw "$project\obj\project.assets.json" | ConvertFrom-Json -AsHashtable
    $notices = foreach ($pack in $runtime.runtimeOptions.includedFrameworks) {
        $id = ($pack.name + '.Runtime.win-x64').ToLowerInvariant()
        $paths = foreach ($folder in $assets.packageFolders.Keys) {
            $dir = Join-Path $folder $id $pack.version
            if (Test-Path -LiteralPath $dir) { $dir }
        }
        $path = $paths | Select-Object -First 1
        if (!$path) { throw "Missing runtime pack $id" }
        $files = Get-ChildItem -LiteralPath $path -File |
            Where-Object { $_.Name -match '^(LICENSE|THIRD-PARTY-NOTICES)(\.txt)?$' } | Sort-Object Name
        if (!$files -or !($files.Name -match '^LICENSE')) { throw "Missing license for $id" }
        foreach ($file in $files) {
            "=== $($pack.name) $($pack.version) / $($file.Name) ==="
            Get-Content -Raw -LiteralPath $file.FullName
        }
    }
    if (!$notices) { throw 'The release must include the .NET runtime' }
    return $notices
}

function New-GlazePackage([switch]$Lite) {
    $suffix = if ($Lite) { '-lite' } else { '' }
    $productName = if ($Lite) { 'Glaze Status Lite' } else { 'Glaze Status' }
    $name = "GlazeStatus-$version-win-x64$suffix"
    $payload = "artifacts\package\$version$suffix"
    & "$PSScriptRoot\publish.ps1" -SelfContained:(!$Lite) -OutputFolder $payload | Out-Host
    $exe = Get-Item -LiteralPath "$payload\GlazeStatus.exe"
    if ($exe.VersionInfo.FileVersion -ne "$version.0") { throw 'Published executable version mismatch' }

    $runtime = (Get-Content -Raw "$project\bin\Release\net8.0-windows\win-x64\GlazeStatus.runtimeconfig.json" |
        ConvertFrom-Json).runtimeOptions
    if ($Lite) {
        if ($runtime.includedFrameworks -or $runtime.frameworks.name -notcontains 'Microsoft.WindowsDesktop.App') {
            throw 'The Lite build must use the installed Windows desktop runtime.'
        }
        $edition = 'Lite 轻量版 · 需要 .NET 8 桌面运行时 x64'
    } else {
        if ($runtime.includedFrameworks.name -notcontains 'Microsoft.WindowsDesktop.App') {
            throw 'The standalone build must include the Windows desktop runtime.'
        }
        $edition = '独立版 · 已包含 .NET 8 桌面运行时 x64'
    }
    Copy-Item -LiteralPath LICENSE -Destination $payload -Force
    $readme = Get-Content -Raw -LiteralPath docs\README.txt
    if (!$readme.StartsWith("Glaze Status $version ")) { throw 'Quick start version mismatch' }
    "$edition`r`n`r`n$readme" | Set-Content -LiteralPath "$payload\README.txt" -Encoding utf8NoBOM
    $notices = @()
    if (!$Lite) { $notices += Get-RuntimeNotices $project }
    $notices += Get-Content -Raw -LiteralPath docs\YamlDotNet.LICENSE.txt
    $notices | Set-Content -LiteralPath "$payload\THIRD-PARTY-NOTICES.txt" -Encoding utf8NoBOM

    # Use an explicit allowlist. Never include a stale PDB, config or other local file.
    $files = @('GlazeStatus.exe','Start-with-GlazeWM.cmd','README.txt','LICENSE','THIRD-PARTY-NOTICES.txt')
    $zip = Join-Path $out "$name-portable.zip"
    $dest = [IO.File]::Create($zip)
    $archive = [IO.Compression.ZipArchive]::new($dest, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in $files) {
            $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $archive, (Join-Path $root $payload $file), $file, [IO.Compression.CompressionLevel]::SmallestSize)
        }
    } finally { $archive.Dispose() }

    $msi = Join-Path $out "$name.msi"
    dotnet tool run wix build installer\Package.wxs -arch x64 -d "Version=$version" -d "Payload=$payload" -d "ProductName=$productName" -pdbtype none -out $msi | Out-Host
    if ($LASTEXITCODE) { throw 'MSI build failed' }
    # ICE91 concerns per-machine installs. This MSI installs only for the current user.
    dotnet tool run wix msi validate -sice ICE91 $msi | Out-Host
    if ($LASTEXITCODE) { throw 'MSI validation failed' }

    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        if ($archive.Entries.Count -ne $files.Count) { throw 'Unexpected ZIP contents' }
        foreach ($file in $files) {
            $entry = $archive.GetEntry($file).Open()
            try { $hash = (Get-FileHash -InputStream $entry).Hash } finally { $entry.Dispose() }
            if ($hash -ne (Get-FileHash -LiteralPath "$payload\$file").Hash) { throw "ZIP mismatch for $file" }
        }
    } finally { $archive.Dispose() }

    Write-Host "Verified $productName ZIP and MSI."
    Get-Item -LiteralPath $zip, $msi
}

Push-Location -LiteralPath $root
try {
    $project = 'src\GlazeStatus'
    $version = ([xml](Get-Content -Raw "$project\GlazeStatus.csproj")).Project.PropertyGroup.Version
    if ($version -cnotmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$' -or
        [int]$Matches[1] -gt 255 -or [int]$Matches[2] -gt 255 -or [int]$Matches[3] -gt 65535) {
        throw "Expected an MSI-compatible major.minor.patch version, got $version"
    }
    if ($Tag -and $Tag -cne "v$version") { throw "Release tag '$Tag' must match v$version" }
    $identity = ([xml](Get-Content -Raw "$project\app.manifest")).assembly.assemblyIdentity
    if ($identity.version -ne "$version.0") { throw "Update app.manifest to $version.0" }

    $out = Join-Path $root "artifacts\release\$version"
    $null = New-Item -ItemType Directory -Path $out -Force
    dotnet tool restore
    if ($LASTEXITCODE) { throw 'WiX restore failed' }

    [IO.FileInfo[]]$packages = @(
        New-GlazePackage
        New-GlazePackage -Lite
    )
    $sums = foreach ($file in $packages) {
        "$((Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $($file.Name)"
    }
    [IO.File]::WriteAllText((Join-Path $out 'SHA256SUMS.txt'), ($sums -join "`n") + "`n")
    Write-Host "Verified Windows x64 packages in $out"
    $sums
} finally {
    Pop-Location
}
