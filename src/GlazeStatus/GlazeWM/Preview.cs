namespace GlazeStatus.GlazeWM;

internal static class Preview
{
    public static Desktop Create()
    {
        string?[] apps = ["Code", "WindowsTerminal", null, "Explorer", null, null, "msedge", null, null];
        var spaces = apps.Select((app, i) => new Workspace((i + 1).ToString(), (i + 1).ToString(), i + 1,
            app == null ? 0 : i == 0 ? 3 : 1, Guid.NewGuid(), app == null ? WindowKind.Empty : WindowKind.Tiling,
            i == 1 ? Direction.Vertical : Direction.Horizontal, app)).ToArray();
        return new([new(Guid.NewGuid(), 0, 0, 0, true, spaces, 0)], false, []);
    }

    public static Desktop Apply(Desktop state, Command command)
    {
        var screen = state.Focused;
        var ws = screen.Current;
        var spaces = screen.Workspaces.ToArray();
        int active = screen.Active;
        int target = Array.FindIndex(spaces, w => w.Name == command.Name);
        switch (command.Op)
        {
            case Operation.Pause: return state with { Paused = !state.Paused };
            case Operation.Workspace when target >= 0: active = target; break;
            case Operation.Move when target >= 0 && target != active && ws.HasWindow:
                spaces[target] = spaces[target] with { Kind = WindowKind.Tiling, Process = ws.Process,
                    WindowCount = spaces[target].WindowCount + 1 };
                spaces[active] = ws with { WindowCount = ws.WindowCount - 1,
                    Kind = ws.WindowCount == 1 ? WindowKind.Empty : ws.Kind,
                    Process = ws.WindowCount == 1 ? null : ws.Process };
                break;
            case Operation.ToggleDirection:
            case Operation.Horizontal:
            case Operation.Vertical:
                bool horizontal = command.Op == Operation.Horizontal ||
                    command.Op == Operation.ToggleDirection && ws.Direction == Direction.Vertical;
                spaces[active] = ws with { Direction = horizontal ? Direction.Horizontal : Direction.Vertical };
                break;
            case Operation.SetTiling: spaces[active] = ws with { Kind = WindowKind.Tiling }; break;
        }
        return state with { Monitors = [screen with { Active = active, Workspaces = spaces }] };
    }
}
