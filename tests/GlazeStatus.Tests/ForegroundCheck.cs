using System.ComponentModel;
using System.Runtime.InteropServices;
using GlazeStatus.Shell;

namespace GlazeStatus.Tests;

// Observe only the test process. A user switching between other applications
// during a desktop test is unrelated to a tooltip taking focus. Check both
// transient foreground events and the actual foreground owner at each step.
internal sealed class ForegroundCheck : IDisposable
{
    private const uint ForegroundEvent = 3;
    private readonly WinEvent _handler;
    private readonly nint _hook;
    private nint _activated;

    public ForegroundCheck()
    {
        _handler = (_, _, hwnd, _, _, _, _) => _activated = hwnd;
        _hook = SetWinEventHook(ForegroundEvent, ForegroundEvent, 0, _handler,
            (uint)Environment.ProcessId, 0, 0);
        if (_hook == 0) throw new Win32Exception();
    }

    public bool Unchanged(nint previous)
    {
        var now = Native.GetForegroundWindow();
        Native.GetWindowThreadProcessId(now, out var owner);
        if (_activated != 0 || owner == Environment.ProcessId)
        {
            Console.WriteLine($"Unexpected test window activation: {_activated}, foreground: {now}.");
            return false;
        }
        if (now != previous) Console.WriteLine("External foreground change, no test window activated.");
        return true;
    }

    public void Dispose()
    {
        UnhookWinEvent(_hook);
        GC.KeepAlive(_handler);
    }

    private delegate void WinEvent(nint hook, uint type, nint hwnd, int obj, int child, uint thread, uint time);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWinEventHook(uint first, uint last, nint module, WinEvent handler,
        uint processId, uint threadId, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(nint handle);
}
