using System.Text.Json;
using GlazeStatus.GlazeWM;
using GlazeStatus.UI;

namespace GlazeStatus.Tests;

internal static partial class Tests
{
    private static readonly Guid MonitorId = Guid.NewGuid();
    private static readonly Guid WorkspaceId = Guid.NewGuid();
    private static readonly Guid WindowId = Guid.NewGuid();
    private static readonly Guid SplitId = Guid.NewGuid();
    private static readonly Guid SecondId = Guid.NewGuid();

    private static object Window(Guid id, string kind = "tiling", bool focus = false) =>
        new { type = "window", id, hasFocus = focus, state = new { type = kind }, processName = "Editor" };

    private static object Space(string name, Guid id, object[] children, bool displayed = true, bool focused = true,
        string? label = null, string direction = "horizontal", Guid[]? order = null) =>
        new { type = "workspace", name, id, hasFocus = focused, isDisplayed = displayed, children, displayName = label,
            tilingDirection = direction, childFocusOrder = order ?? [] };

    private static object MonitorData(object[] children, int x = 0, bool focus = true, Guid? id = null) =>
        new { type = "monitor", id = id ?? MonitorId, hasFocus = focus, x, y = 0,
            handle = focus ? 11 : 22, children };

    private static JsonElement Tree(params object[] monitors) => JsonSerializer.SerializeToElement(new { monitors });

    private static WorkspaceConfig[] Config() => WorkspaceConfig.Parse("""
        # Empty workspaces may disappear from query monitors.
        general:
          startup_commands: ['shell-exec zebar']
        workspaces:
          - name: '1'
            display_name: "主屏 #1" # comment
          - name: 2
            bind_to_monitor: 1
          - name: 'web'
            display_name: "Web & 文档"
            keep_alive: false
          - name: '4'
            bind_to_monitor: 8
          - name: 'web'
          - name: " "
          - { name: '5', bind_to_monitor: 0 }
        binding_modes:
          - name: resize
        """);

    private static void StateTests()
    {
        var config = Config();
        Check(config.Select(c => c.Name).SequenceEqual(["1", "2", "web", "4", "5"]),
            "YAML names, inline objects, numeric values, order and duplicates");
        Check(config[0].DisplayName == "主屏 #1" && config[1].BindToMonitor == 1 &&
            config[2].DisplayName == "Web & 文档", "YAML labels, quotes, comments and bindings");
        Check(WorkspaceConfig.Parse("workspaces: [").Length == 0 && WorkspaceConfig.Parse("").Length == 0 &&
            WorkspaceConfig.Parse("other: []").Length == 0, "malformed and absent config fall back to active spaces");
        var split = new { type = "split", id = SplitId, hasFocus = true, tilingDirection = "vertical",
            children = new[] { Window(SecondId), Window(WindowId, focus:true) } };
        var tree = Tree(MonitorData([Space("1", WorkspaceId, [Window(Guid.NewGuid()), split]),
                Space("dynamic", Guid.NewGuid(), [], false, false)]),
            MonitorData([Space("2", Guid.NewGuid(), [Window(Guid.NewGuid()), Window(SecondId, "floating")],
                focused:false, label:"聊天", order:[SecondId])], -1920, false, Guid.NewGuid()));
        var state = StateReader.Read(tree, config, false, []);
        var current = state.Focused.Current;
        Check(current.WindowCount == 3 && current.Subject == WindowId && current.Process == "Editor",
            "nested windows counted once, focused leaf is the command subject");
        Check(current.Direction == Direction.Vertical && current.CanSplit,
            "nested split overrides the workspace direction");
        Check(current.Label == "主屏 #1" && state.Monitors[1].Current.Label == "聊天",
            "configured and live display names");
        Check(state.Focused.Workspaces.Select(w => w.Name).SequenceEqual(["1", "web", "4", "5", "dynamic"]) &&
            state.Monitors[1].Workspaces.Length == 1, "dormant, bound, missing-monitor and dynamic workspaces merged");
        Check(state.Monitors[1].Current is { Kind: WindowKind.Floating, CanSplit: false, Number: 2 } remote &&
            remote.Subject == SecondId, "last focus on inactive screen uses childFocusOrder");
        Check(state.OnScreen(22, 0, 0) == state.Monitors[1] && state.OnScreen(0, -1920, 0) == state.Monitors[1] &&
            state.OnScreen(123, 888, 888) == null, "monitor handle before coordinates, missing monitor ignored");
        Check(state.Matches(StateReader.Read(tree, config, false, [])) &&
            !state.Matches(state with { Paused = true }) && !state.Matches(state with { Modes = [new("resize", "调整")] }),
            "state deduplication catches pause and binding mode changes");

        var empty = StateReader.Read(Tree(MonitorData([Space("web", WorkspaceId, [], direction:"vertical")])), config, false, []);
        Check(empty.Focused.Current is { Kind: WindowKind.Empty, WindowCount: 0, CanSplit: true, HasWindow: false } space &&
            space.Subject == WorkspaceId && space.Direction == Direction.Vertical, "empty workspace itself can set direction");
        Check(empty.Focused.Workspaces[0] is { CanSplit:false, Subject: var subject } && subject == Guid.Empty,
            "dormant workspace cannot receive a direction command");
        Check(StripPlan.Fit(empty.Focused, new(HideEmpty:true), false, 800).Shown.SequenceEqual([2]),
            "hiding empty workspaces keeps the selected empty workspace");
        var noConfig = StateReader.Read(tree, [], true, []);
        Check(noConfig.Monitors.Sum(m => m.Workspaces.Length) == 3 && noConfig.Paused, "active-only fallback");
        var modes = StateReader.ReadModes(JsonSerializer.SerializeToElement(new
        {
            bindingModes = new[] { new { name = "resize", displayName = "调整大小" } }
        }));
        Check(modes.Single() == new BindingMode("resize", "调整大小"), "mode label and command key are distinct");
    }

    private static void CommandTests()
    {
        var state = StateReader.Read(Tree(MonitorData([Space("1", WorkspaceId, [Window(WindowId)])])),
            Config(), false, [new("resize", "调整大小")]);
        string? Build(Operation op, string? name = null) => Commands.Build(state, state.Focused, new(op, name));
        Check(Build(Operation.Workspace, "web") == "command focus --workspace=web", "workspace command uses name, not display label");
        Check(Build(Operation.Move, "web") == $"command --id {WindowId} move --workspace=web",
            "send only the selected window");
        Check(Build(Operation.Workspace, "1") == null && Build(Operation.Move, "1") == null &&
            Build(Operation.Workspace, "missing") == null, "no redundant or unknown workspace target");
        Check(!Commands.ValidName("a b") && !Commands.ValidName("a\nb") && Commands.ValidName("项目-A"),
            "IPC arguments respect whitespace splitting");
        Check(Build(Operation.ToggleDirection) == $"command --id {WindowId} toggle-tiling-direction" &&
            Build(Operation.Vertical) == $"command --id {WindowId} set-tiling-direction vertical" &&
            Build(Operation.Horizontal) == $"command --id {WindowId} set-tiling-direction horizontal",
            "toggle and explicit directions target the leaf ID");
        Check(Build(Operation.ExitMode, "resize") == "command wm-disable-binding-mode --name=resize" &&
            Build(Operation.ExitMode, "other") == null, "exit only the enabled binding mode");
        state = state with { Paused = true };
        Check(Build(Operation.Pause) == "command wm-toggle-pause" && Build(Operation.Move, "web") == null &&
            Build(Operation.Workspace, "2") == null && Build(Operation.ToggleDirection) == null,
            "resume still works while all other operations are paused");
        foreach (var kind in new[] { "fullscreen", "floating", "minimized" })
        {
            state = StateReader.Read(Tree(MonitorData([Space("1", WorkspaceId, [Window(WindowId, kind)])])), Config(), false, []);
            Check(Build(Operation.ToggleDirection) == null && Build(Operation.Vertical) == null &&
                Build(Operation.SetTiling) == (kind == "minimized" ? null : $"command --id {WindowId} set-tiling"),
                "appropriate non-tiling action for " + kind);
        }
        state = StateReader.Read(Tree(MonitorData([Space("1", WorkspaceId, [])])), Config(), false, []);
        Check(Build(Operation.Move, "web") == null && Build(Operation.ToggleDirection) ==
            $"command --id {WorkspaceId} toggle-tiling-direction", "empty workspace actions");
        using var model = new StatusModel(new(), preview:true);
        var first = model.State!.Focused;
        model.Dispatch(first, new(Operation.Workspace, "2"));
        model.Dispatch(first, new(Operation.Vertical));
        model.Dispatch(first, new(Operation.Workspace, "4"));
        Check(model.State.Focused.Current.Name == "2" && model.State.Focused.Current.Direction == Direction.Vertical,
            "stale controls cannot operate on a newly focused workspace");
        model.Dispatch(model.State.Focused, new(Operation.Move, "3"));
        Check(model.State.Focused.Current.WindowCount == 0 && model.State.Focused.Workspaces[2].WindowCount == 1,
            "preview actions stay local and moving a window leaves focus in place");
    }
}
