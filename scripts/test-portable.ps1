#requires -Version 7.2
# Run on an interactive desktop with default strip preferences. Only operate on
# the private preview started here, never on another copy or real workspaces.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Executable)
$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $Executable).Path
if ((Get-Item -LiteralPath $exe).VersionInfo.ProductName -ne 'Glaze Status') { throw 'Unexpected program' }
if (Get-Process -Name GlazeStatus -ErrorAction SilentlyContinue) { throw 'Exit Glaze Status before testing.' }

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
if (!('GlazePreviewWindow' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class GlazePreviewWindow
{
    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    public static IntPtr Find(int pid)
    {
        var bar = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
        if (bar == IntPtr.Zero) return IntPtr.Zero;
        var child = FindWindowEx(bar, IntPtr.Zero, null, "Glaze Status");
        GetWindowThreadProcessId(child, out var owner);
        return owner == pid ? child : IntPtr.Zero;
    }
}
"@
}

function Get-PreviewButton([string]$Name) {
    $filter = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,
        [Windows.Automation.ControlType]::Button)
    for ($i=0; $i -lt 150; $i++) {
        if ($app.HasExited) { throw "Preview exited with code $($app.ExitCode)" }
        $handle = [GlazePreviewWindow]::Find($app.Id)
        if ($handle -ne 0) {
            $strip = [Windows.Automation.AutomationElement]::FromHandle($handle)
            $found = $strip.FindAll([Windows.Automation.TreeScope]::Descendants, $filter)
            foreach ($button in $found) {
                if ($button.Current.Name -like $Name) { return $button }
            }
        }
        if ($i -in 30,90) {
            $visible = if ($handle -ne 0) { $found.Count } else { 0 }
            Write-Host "Waiting for '$Name' (process $($app.Id), taskbar child $handle, $visible buttons)."
        }
        Start-Sleep -Milliseconds 100
    }
    throw "Missing preview button $Name"
}

function Invoke-PreviewButton([Windows.Automation.AutomationElement]$Button) {
    if ($Button.Current.ProcessId -ne $app.Id) {throw 'Unexpected UI owner'}
    $Button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}

$app = Start-Process -FilePath $exe -ArgumentList '--demo' -WorkingDirectory (Split-Path $exe -Parent) -WindowStyle Hidden -PassThru
try {
    Write-Host "Testing $exe (process $($app.Id))"
    $null = Get-PreviewButton '退出预览'
    $first = Get-PreviewButton '平铺方向 水平排列'
    $before = $first.Current.BoundingRectangle
    Invoke-PreviewButton $first
    $second = Get-PreviewButton '平铺方向 垂直排列'
    if ($second.Current.BoundingRectangle -ne $before) {throw 'Direction icon moved'}
    Invoke-PreviewButton $second
    $null = Get-PreviewButton '平铺方向 水平排列'
    Invoke-PreviewButton (Get-PreviewButton '工作区 2 *')
    $null = Get-PreviewButton '平铺方向 垂直排列'
    $runtime = @((Get-Process -Id $app.Id).Modules | Where-Object ModuleName -eq 'coreclr.dll')
    if ($runtime.Count -gt 0) {
        Write-Host "Desktop runtime loaded from $($runtime[0].FileName)"
    } else {
        Write-Host 'Bundled desktop runtime is active.'
    }
    Write-Host "Verified preview, icon bounds, direction and workspace actions for $exe"
} finally {
    if (!$app.HasExited) {
        $closing = Start-Process -FilePath $exe -ArgumentList '--exit' -WindowStyle Hidden -PassThru
        if (!$closing.WaitForExit(8000) -or !$app.WaitForExit(8000)) { throw 'Preview did not close' }
    }
    if ($app.ExitCode -ne 0) { throw "Preview exit code $($app.ExitCode)" }
}
