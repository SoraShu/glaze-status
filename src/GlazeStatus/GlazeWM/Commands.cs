namespace GlazeStatus.GlazeWM;

internal enum Operation { Workspace, Move, ToggleDirection, Horizontal, Vertical, SetTiling, Pause, ExitMode }
internal readonly record struct Command(Operation Op, string? Name = null);

internal static class Commands
{
    // The IPC server tokenizes on whitespace. Quoting a multi-word name
    // would change the target, so only send one unambiguous argument.
    public static bool ValidName(string? value) =>
        !string.IsNullOrWhiteSpace(value) && !value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c));

    public static string? Build(Desktop desktop, MonitorState screen, Command command)
    {
        if (command.Op == Operation.Pause) return "command wm-toggle-pause";
        if (desktop.Paused) return null;
        var current = screen.Current;
        string subject = $"command --id {current.Subject:D} ";
        var name = command.Name;
        if (command.Op is Operation.Workspace or Operation.Move)
        {
            if (!ValidName(name) || !desktop.Monitors.Any(m => m.Workspaces.Any(w => w.Name == name))) return null;
            if (command.Op == Operation.Move)
                return current.HasWindow && name != current.Name ? subject + $"move --workspace={name}" : null;
            // Refocusing the current workspace can jump to the previous one
            // when general.toggle_workspace_on_refocus is enabled.
            return desktop.Focused.Current.Name != name ? $"command focus --workspace={name}" : null;
        }

        return command.Op switch
        {
            Operation.ToggleDirection when current.CanSplit => subject + "toggle-tiling-direction",
            Operation.Horizontal when current.CanSplit => subject + "set-tiling-direction horizontal",
            Operation.Vertical when current.CanSplit => subject + "set-tiling-direction vertical",
            Operation.SetTiling when current.HasWindow && current.Kind is WindowKind.Floating or WindowKind.Fullscreen
                => subject + "set-tiling",
            Operation.ExitMode when ValidName(name) && desktop.Modes.Any(m => m.Name == name)
                => $"command wm-disable-binding-mode --name={name}",
            _ => null
        };
    }
}
