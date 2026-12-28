using System.Text.Json;

namespace GlazeStatus.GlazeWM;

internal enum Direction { Unknown, Horizontal, Vertical }
internal enum WindowKind { Empty, Tiling, Floating, Fullscreen, Minimized, Unknown }

internal sealed record BindingMode(string Name, string Label);

internal sealed record Workspace(string Name, string Label, int Number, int WindowCount,
    Guid Subject, WindowKind Kind, Direction Direction, string? Process = null)
{
    public bool CanSplit => Subject != Guid.Empty && Kind is WindowKind.Empty or WindowKind.Tiling &&
        Direction != Direction.Unknown;
    public bool HasWindow => WindowCount > 0 && Subject != Guid.Empty && Kind != WindowKind.Unknown;
    public string Title => Label == Name ? Name : $"{Label} ({Name})";
}

internal sealed record MonitorState(Guid Id, nint Handle, int X, int Y, bool HasFocus,
    Workspace[] Workspaces, int Active)
{
    public Workspace Current => Workspaces[Active];

    public bool Matches(MonitorState other) =>
        (Id, Handle, X, Y, HasFocus, Active) == (other.Id, other.Handle, other.X, other.Y, other.HasFocus, other.Active)
        && Workspaces.SequenceEqual(other.Workspaces);
}

internal sealed record Desktop(MonitorState[] Monitors, bool Paused, BindingMode[] Modes)
{
    public MonitorState Focused => Monitors.FirstOrDefault(m => m.HasFocus) ?? Monitors[0];

    public MonitorState? OnScreen(nint handle, int x, int y) =>
        Monitors.FirstOrDefault(m => handle != 0 && m.Handle == handle) ??
        Monitors.FirstOrDefault(m => m.X == x && m.Y == y);

    public bool Matches(Desktop other) => Paused == other.Paused && Modes.SequenceEqual(other.Modes) &&
        Monitors.Length == other.Monitors.Length && Monitors.Zip(other.Monitors).All(p => p.First.Matches(p.Second));
}

internal static class StateReader
{
    public static Desktop Read(JsonElement data, WorkspaceConfig[] configured, bool paused, BindingMode[] modes)
    {
        var monitors = data.GetProperty("monitors").EnumerateArray().ToArray();
        if (monitors.Length == 0) throw new InvalidDataException("No monitors in GlazeWM response.");
        int focused = Math.Max(0, Array.FindIndex(monitors, m => m.Flag("hasFocus")));
        var live = new Dictionary<string, (int Monitor, JsonElement Space)>(StringComparer.Ordinal);
        for (int i = 0; i < monitors.Length; i++)
        {
            foreach (var space in monitors[i].GetProperty("children").EnumerateArray())
                if (space.Text("name") is { Length: > 0 } name)
                    live[name] = (i, space);
        }

        // Match GlazeWM's own activation rule. Live positions take precedence
        // over bindings, unbound dormant workspaces open on the focused screen.
        var ordered = configured.Concat(live.Keys.Select(name => new WorkspaceConfig { Name = name }))
            .DistinctBy(w => w.Name).ToArray();
        var screens = monitors.Select((monitor, index) =>
        {
            var spaces = new List<Workspace>();
            int active = -1;
            var displayed = FocusChild(monitor);
            for (int i = 0; i < ordered.Length; i++)
            {
                var definition = ordered[i];
                if (live.TryGetValue(definition.Name, out var item))
                {
                    if (item.Monitor != index) continue;
                    if (item.Space.Flag("isDisplayed") || (active < 0 && item.Space.Text("id") == displayed.Text("id")))
                        active = spaces.Count;
                    spaces.Add(ReadSpace(item.Space, definition, i + 1));
                }
                else
                {
                    int bound = definition.BindToMonitor ?? -1;
                    int owner = bound >= 0 && bound < monitors.Length ? bound : focused;
                    if (owner != index) continue;
                    spaces.Add(new(definition.Name, Label(definition), i + 1, 0,
                        Guid.Empty, WindowKind.Empty, Direction.Unknown));
                }
            }
            if (active < 0) throw new InvalidDataException("No displayed workspace for monitor.");
            return new MonitorState(monitor.GetProperty("id").GetGuid(), (nint)monitor.Number("handle"),
                (int)monitor.Number("x"), (int)monitor.Number("y"), index == focused, spaces.ToArray(), active);
        }).ToArray();
        return new(screens, paused, modes);
    }

    public static BindingMode[] ReadModes(JsonElement data) => data.GetProperty("bindingModes")
        .EnumerateArray().Where(m => m.Text("name") is { Length: > 0 })
        .Select(m => new BindingMode(m.Text("name")!, NonEmpty(m.Text("displayName")) ?? m.Text("name")!))
        .ToArray();

    private static Workspace ReadSpace(JsonElement space, WorkspaceConfig definition, int number)
    {
        var subject = space;
        var direction = Direction.Unknown;
        // A split can be nested arbitrarily. The direct parent of the focused
        // leaf defines its next split. Empty workspaces are themselves targets.
        while (subject.Text("type") != "window")
        {
            direction = subject.Text("tilingDirection") switch
            {
                "horizontal" => Direction.Horizontal,
                "vertical" => Direction.Vertical,
                _ => Direction.Unknown
            };
            var next = FocusChild(subject);
            if (next.ValueKind == JsonValueKind.Undefined) break;
            subject = next;
        }

        var kind = subject.Text("type") == "workspace" ? WindowKind.Empty :
            subject.TryGetProperty("state", out var state) ? state.Text("type") switch
            {
                "tiling" => WindowKind.Tiling,
                "floating" => WindowKind.Floating,
                "fullscreen" => WindowKind.Fullscreen,
                "minimized" => WindowKind.Minimized,
                _ => WindowKind.Unknown
            } : WindowKind.Unknown;
        return new(definition.Name, NonEmpty(space.Text("displayName")) ?? Label(definition), number,
            Count(space), subject.GetProperty("id").GetGuid(), kind, direction, subject.Text("processName"));
    }

    private static JsonElement FocusChild(JsonElement parent)
    {
        if (!parent.TryGetProperty("children", out var children) || children.GetArrayLength() == 0) return default;
        foreach (var child in children.EnumerateArray())
            if (child.Flag("hasFocus")) return child;
        // Non-focused monitors have no hasFocus leaf. Their focus order still
        // records which window a direction command should target.
        if (parent.TryGetProperty("childFocusOrder", out var order) && order.GetArrayLength() > 0)
        {
            var last = order[0].GetString();
            foreach (var child in children.EnumerateArray())
                if (child.Text("id") == last) return child;
        }
        return children[0];
    }

    private static int Count(JsonElement node) => node.Text("type") == "window" ? 1 :
        node.TryGetProperty("children", out var children) ? children.EnumerateArray().Sum(Count) : 0;

    private static string Label(WorkspaceConfig definition) => NonEmpty(definition.DisplayName) ?? definition.Name;
    private static string? NonEmpty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;
    private static string? Text(this JsonElement e, string key) => e.ValueKind == JsonValueKind.Object &&
        e.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static bool Flag(this JsonElement e, string key) =>
        e.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.True;
    private static long Number(this JsonElement e, string key) =>
        e.TryGetProperty(key, out var value) && value.TryGetInt64(out long n) ? n : 0;
}
