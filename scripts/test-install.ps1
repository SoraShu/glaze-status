#requires -Version 7.2
# Only run on a clean Windows test account. Never touch a user's existing installation.
[CmdletBinding()]
param([Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root "artifacts\release\$Version"
$base = Join-Path $out "GlazeStatus-$Version-win-x64"
$installDir = Join-Path $env:LOCALAPPDATA 'Glaze Status'
$menu = Join-Path ([Environment]::GetFolderPath('Programs')) 'Glaze Status'
$key = 'HKCU:\Software\SoraShu\GlazeStatus'
$uninstall = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall'
$exe = Join-Path $installDir 'GlazeStatus.exe'

function Get-GlazeProducts {
    Get-ChildItem -LiteralPath $uninstall -ErrorAction SilentlyContinue |
        Get-ItemProperty | Where-Object DisplayName -In 'Glaze Status','Glaze Status Lite'
}

function Assert-CleanAccount {
    if ((Test-Path -LiteralPath $installDir) -or (Test-Path -LiteralPath $menu) -or
        (Get-ItemProperty -LiteralPath $key -Name Version -ErrorAction SilentlyContinue) -or
        (Get-GlazeProducts) -or (Get-Process -Name GlazeStatus -ErrorAction SilentlyContinue)) {
        throw 'Expected a clean Windows account without Glaze Status.'
    }
}

function Invoke-GlazeInstaller([string]$Action, [string]$Suffix) {
    $log = Join-Path $root "artifacts\msi-$Action$Suffix.log"
    $arguments = "/$Action `"$base$Suffix.msi`" /qn /norestart /L*v `"$log`""
    $process = Start-Process -FilePath msiexec.exe -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0) {
        Get-Content -LiteralPath $log | Select-String -Pattern 'Return value 3' -Context 12,1
        throw "msiexec /$Action returned $($process.ExitCode)"
    }
}

function Test-GlazeEdition([string]$Suffix) {
    $name = if ($Suffix -eq '-lite') { 'Glaze Status Lite' } else { 'Glaze Status' }
    $products = @(Get-GlazeProducts)
    if ($products.Count -ne 1 -or $products[0].DisplayName -ne $name -or
        $products[0].DisplayVersion -ne $Version -or
        (Get-Item -LiteralPath $exe).VersionInfo.FileVersion -ne "$Version.0" -or
        (Get-ItemPropertyValue -LiteralPath $key -Name Version) -ne $Version) {
        throw "Expected a single $name $Version installation."
    }
    $archive = [IO.Compression.ZipFile]::OpenRead("$base$Suffix-portable.zip")
    try {
        if (Compare-Object ($archive.Entries.Name) (Get-ChildItem -LiteralPath $installDir -File).Name) {
            throw 'MSI and ZIP file lists differ.'
        }
        foreach ($entry in $archive.Entries) {
            $stream = $entry.Open()
            try { $hash = (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
            if ((Get-FileHash -LiteralPath (Join-Path $installDir $entry.Name)).Hash -ne $hash) {
                throw "Installed file differs from ZIP: $($entry.Name)"
            }
        }
    } finally { $archive.Dispose() }

    $shell = New-Object -ComObject WScript.Shell
    $links = @{ 'Glaze Status' = ''; 'Glaze Status with GlazeWM' = '--start' }
    foreach ($item in $links.GetEnumerator()) {
        $path = Join-Path $menu "$($item.Key).lnk"
        $link = $shell.CreateShortcut($path)
        if (!(Test-Path -LiteralPath $path) -or $link.TargetPath -ne $exe -or $link.Arguments -ne $item.Value) {
            throw "Invalid shortcut: $($item.Key)"
        }
    }
    # Exercise the published entry point without requiring Explorer or starting GlazeWM.
    $app = Start-Process -FilePath $exe -ArgumentList '--exit' -WindowStyle Hidden -PassThru
    if (!$app.WaitForExit(30000) -or $app.ExitCode -ne 0) { throw 'Installed application failed to start' }
    Write-Host "Verified $name $Version, installation, ZIP contents, shortcuts and entry point."
}

Assert-CleanAccount
foreach ($first in '', '-lite') {
    $other = if ($first -eq '') { '-lite' } else { '' }
    Invoke-GlazeInstaller 'i' $first
    $current = $first
    try {
        Test-GlazeEdition $current
        Invoke-GlazeInstaller 'i' $other
        $current = $other
        Test-GlazeEdition $current
    } finally {
        Invoke-GlazeInstaller 'x' $current
    }
    Assert-CleanAccount
    Write-Host "Verified edition switch and uninstall of GlazeStatus$other."
}
