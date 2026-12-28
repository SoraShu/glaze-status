using System.ComponentModel;
using System.Diagnostics;

namespace GlazeStatus.GlazeWM;

internal static class Launcher
{
    public static void StartMissing()
    {
        using var current = Process.GetCurrentProcess();
        var processes = Process.GetProcessesByName("glazewm");
        try
        {
            foreach (var candidate in processes)
            {
                try { if (candidate.SessionId == current.SessionId && !candidate.HasExited) return; }
                catch (InvalidOperationException) { /* exited during enumeration */ }
            }
        }
        finally { foreach (var process in processes) process.Dispose(); }

        var cli = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "glzr.io", "GlazeWM", "cli", "glazewm.exe");
        var path = File.Exists(cli) ? cli :
            (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
                .Where(Path.IsPathFullyQualified).Select(dir => Path.Combine(dir, "glazewm.exe"))
                .FirstOrDefault(File.Exists);
        if (path == null) throw new FileNotFoundException("未找到 GlazeWM。");
        // Use the official CLI launcher for UIAccess installations.
        using var started = Process.Start(new ProcessStartInfo(path, "start")
        {
            WorkingDirectory = Path.GetDirectoryName(path)!,
            UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
        });
        if (started == null) throw new Win32Exception();
    }
}
