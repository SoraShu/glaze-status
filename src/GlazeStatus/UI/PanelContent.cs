using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using GlazeStatus.GlazeWM;
using GlazeStatus.Shell;
using static GlazeStatus.UI.Visuals;

namespace GlazeStatus.UI;

internal sealed class PanelContent(StatusModel model, Palette p, Action<Tab> navigate, Action close, Action exit, bool vertical)
{
    private const double InnerWidth = 318;
    private Preferences Prefs => model.Preferences;

    public FrameworkElement Render(Tab tab, MonitorState? screen, double maxHeight)
    {
        var main = Column();
        if (screen != null && model.State?.Paused == false)
        {
            var tabs = Row();
            foreach (var (item, title, icon) in new[] { (Tab.Workspaces, "工作区", "\uE80A"), (Tab.Settings, "设置", "\uE713") })
            {
                bool selected = tab == item;
                var ink = selected ? p.Accent : p.Muted;
                var label = Row(Symbol(icon, ink, 14), Label(title, ink, 13, true).Space(8));
                tabs.Children.Add(Button(label, title, () => navigate(item),
                    156, 32, selected ? p.Tint : null).Space(0, 0, item == Tab.Settings ? 0 : 6));
            }
            main.Children.Add(tabs);
            main.Children.Add(Line());
        }
        else tab = Tab.Settings;

        main.Children.Add(tab == Tab.Workspaces ? WorkspaceList(screen!) : Settings(screen));
        var outer = new Grid { Width = InnerWidth + 28, Margin = new(10), UseLayoutRounding = true };
        outer.Children.Add(new Border
        {
            CornerRadius = new(12), Background = p.Surface,
            Effect = new DropShadowEffect { ShadowDepth = 2, Opacity = .24, BlurRadius = 12, Color = Colors.Black }
        });
        outer.Children.Add(new Border
        {
            CornerRadius = new(12), Background = p.Surface, BorderBrush = p.Rule,
            BorderThickness = new(1), Padding = new(13, 12, 13, 12),
            Child = new ScrollViewer
            {
                Content = main, MaxHeight = Math.Max(120, maxHeight - 50),
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false
            }
        });
        return outer;
    }

    private Border Line() => new Border { Height = 1, Background = p.Rule }.Space(0,10,0,10);

    private void Run(MonitorState screen, Command action)
    {
        close();
        model.Dispatch(screen, action);
    }

    private Button Tile(FrameworkElement content, string name, Action action, bool active,
        double height, string? tip = null)
    {
        var button = Button(content, name, action, height:height, background:active ? p.Tint : p.Card, tip:tip);
        button.BorderBrush = active ? p.Accent : p.Rule;
        button.BorderThickness = new(.8);
        return button;
    }

    private Button Choice(string text, Action action, bool selected = false, bool enabled = true, string? tip = null)
    {
        var button = Tile(Label(text, selected ? p.Accent : p.Text, 12, selected),
            text, action, selected, 32, tip);
        button.IsEnabled = enabled;
        return button;
    }

    private static UniformGrid Across(params Button[] items)
    {
        var row = new UniformGrid { Columns = items.Length, Margin = new(-3,0,-3,0) };
        foreach (var button in items) row.Children.Add(button.Space(3,0,3));
        return row;
    }

    private static ScrollViewer List(StackPanel items) => new()
    {
        Content = items, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 330,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false
    };

    private FrameworkElement WorkspaceList(MonitorState screen)
    {
        var rows = Column();
        foreach (var ws in screen.Workspaces)
        {
            bool active = ws == screen.Current;
            var color = active ? p.Accent : p.Text;
            string title = StripPlan.Name(Prefs, ws);
            var name = Label(title, color, 13, true, 96);
            string info = ws.WindowCount == 0 ? "空工作区" : ws.Process ?? "已打开窗口";
            if (Prefs.Numbered && title != ws.Label) info = ws.Label;
            var count = Label(ws.WindowCount > 0 ? $"{ws.WindowCount} 个窗口" : "", p.Muted, 11, false, 53);
            count.TextAlignment = TextAlignment.Right;
            var content = Row(Dot(active ? p.Accent : ws.WindowCount == 0 ? p.Rule : p.Hint, 5).Space(10, 0, 10),
                name, Label(info, ws.WindowCount > 0 ? p.Muted : p.Hint, 12, false, 108), count.Space(6));
            if (active) content.Children.Add(Symbol("\uE73E", p.Accent, 13).Space(6));
            var target = Button(content, $"切换到工作区 {ws.Title}", () =>
            {
                if (!active && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Shift)
                    Run(screen, new(Operation.Move, ws.Name));
                else Run(screen, new(Operation.Workspace, ws.Name));
            }, height:34, background:active ? p.Tint : null,
                tip:$"{ws.Title} · {ws.WindowCount} 个窗口");
            target.HorizontalContentAlignment = HorizontalAlignment.Left;
            rows.Children.Add(target.Space(0, 0, 0, 2));
            if (active && screen.Workspaces.Length > 9)
                target.Loaded += (_, _) => target.BringIntoView();
        }
        var current = screen.Current;
        var body = Column(List(rows), Line());
        if (current.CanSplit)
        {
            var title = current.Kind == WindowKind.Empty ? "首个窗口的平铺方向" : "当前窗口的平铺方向";
            body.Children.Add(Row(Label(title, p.Text, 13, true, 200).Space(4),
                DirectionChoice(Direction.Horizontal, Operation.Horizontal),
                DirectionChoice(Direction.Vertical, Operation.Vertical).Space(6)));
        }
        else
        {
            var row = Row(TileVisual.Icon(current, p.Accent).Space(5),
                Label(TileVisual.Description(current), p.Text, 13, true, 170).Space(9));
            if (current.Kind is WindowKind.Floating or WindowKind.Fullscreen)
                row.Children.Add(Button(Label("恢复平铺", p.Accent, 12, true), "恢复平铺",
                    () => Run(screen, new(Operation.SetTiling)), 108, 32, p.Tint));
            body.Children.Add(row);
        }
        if (current.HasWindow)
            body.Children.Add(Label("Shift + 点击其他工作区可移入当前窗口", p.Muted, 11).Space(4, 10, 0, 2));
        return body;

        Button DirectionChoice(Direction direction, Operation operation)
        {
            bool selected = current.Direction == direction;
            var ink = selected ? p.Accent : p.Text;
            var name = TileVisual.DirectionName(direction);
            var button = Tile(new DirectionGlyph(direction, ink), name,
                () => Run(screen, new(operation)), selected, 34, name);
            button.Width = 54;
            return button;
        }
    }

    private FrameworkElement Settings(MonitorState? screen)
    {
        var state = model.State;
        bool paused = state?.Paused == true;
        string status = model.IsPreview ? "预览模式" : model.Starting ? "正在连接" :
            screen == null ? "未连接" : paused ? "已暂停" : "已连接";
        var body = Column(Row(new DirectionGlyph(Direction.Horizontal, p.Accent, 21, 17),
            Label("Glaze Status", p.Text, 15, true, 200).Space(9),
            Dot(screen == null || paused || model.IsPreview ? p.Warning : p.Success, 6),
            Label(status, p.Muted, 12).Space(7)).Space(4, 3, 0, 4));
        if (screen == null)
        {
            body.Children.Add(Label("正在等待 GlazeWM，可按现有配置启动。", p.Muted, 12).Space(4, 7, 0, 10));
            var start = Button(Label("启动 GlazeWM", p.OnAccent, 12, true), "启动 GlazeWM",
                () => { close(); _ = model.StartAsync(); }, height:35, background:p.Accent);
            start.IsEnabled = !model.Starting;
            body.Children.Add(Across(start, Choice("试用预览", () => { close(); model.TogglePreview(); })));
        }
        else
        {
            string pauseLabel = paused ? "恢复窗口管理" : "暂停窗口管理";
            var pause = Choice(pauseLabel, () => Run(screen, new(Operation.Pause)), paused);
            var item = model.IsPreview
                ? Choice("退出预览", () => { close(); model.TogglePreview(); })
                : Choice("查看工作区", () => navigate(Tab.Workspaces), enabled:!paused);
            body.Children.Add(Across(pause, item).Space(-3, 10, -3));
            if (!paused)
                foreach (var mode in state!.Modes)
                    body.Children.Add(Choice($"退出模式 · {mode.Label}", () =>
                        Run(screen, new(Operation.ExitMode, mode.Name))).Space(0, 6));
        }
        body.Children.Add(Line());
        body.Children.Add(Selector("位置", vertical ? ["自动", "靠上", "靠下"] : ["自动", "靠左", "靠右"], (int)Prefs.Position,
            i => model.Configure(Prefs with { Position = (Anchor)i })));
        body.Children.Add(Selector("外观", ["跟随", "浅色", "深色"], (int)Prefs.Theme,
            i => model.Configure(Prefs with { Theme = (Theme)i })).Space(0, 6));
        body.Children.Add(Line());
        body.Children.Add(Switch("隐藏空工作区", Prefs.HideEmpty, () => Prefs with { HideEmpty = !Prefs.HideEmpty }));
        body.Children.Add(Switch("用数字代替工作区名称", Prefs.Numbered, () => Prefs with { Numbered = !Prefs.Numbered }));
        body.Children.Add(Switch("紧凑模式", Prefs.Compact, () => Prefs with { Compact = !Prefs.Compact }));
        body.Children.Add(Line());
        body.Children.Add(Row(Label(model.IsPreview ? "预览时的设置不会写入磁盘" : "退出不会停止 GlazeWM",
            p.Muted, 11, false, 204).Space(5),
            Button(Row(Symbol("\uE7E8", p.Muted, 13), Label("退出小工具", p.Muted, 12).Space(7)),
                "退出小工具", () => { close(); exit(); }, 109, 30)));
        return body;
    }

    private StackPanel Selector(string name, string[] labels, int current, Action<int> change)
    {
        var row = Row(Label(name, p.Text, 13, false, 91).Space(5));
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            var ink = current == i ? p.Accent : p.Muted;
            row.Children.Add(Button(Label(labels[i], ink, 12, current == i), $"{name} {labels[i]}",
                () => change(index), 72, 30, current == i ? p.Tint : null).Space(2));
        }
        return row;
    }

    private Button Switch(string text, bool on, Func<Preferences> update)
    {
        var knob = Dot(on ? p.OnAccent : p.Card, 12);
        knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        var track = new Border
        {
            Background = on ? p.Accent : p.Hint, CornerRadius = new(10), Padding = new(3),
            Width = 34, Height = 18, Child = knob
        };
        return Button(Row(Label(text, p.Text, 13, false, 272), track),
            $"{text}，{(on ? "开" : "关")}", () => model.Configure(update()), height:34);
    }
}
