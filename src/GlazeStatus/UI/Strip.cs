using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GlazeStatus.GlazeWM;
using GlazeStatus.Shell;
using static GlazeStatus.UI.Visuals;

namespace GlazeStatus.UI;

internal enum Tab { Workspaces, Settings }

internal sealed class Strip(StatusModel model, Palette colors, TaskbarInfo bar, Action<Tab, FrameworkElement> open)
{
    private readonly Preferences _prefs = model.Preferences;

    public FrameworkElement Create(MonitorState? screen, int available, int thickness)
    {
        bool side = bar.Vertical;
        var body = Axis();
        // Rounding each stacked slot separately can overflow at fractional DPI.
        body.UseLayoutRounding = false;
        int cross = side && !_prefs.Compact ? Math.Max(18, thickness - 4) : Math.Min(32, thickness);
        body.MouseRightButtonUp += (_, e) => { e.Handled = true; open(Tab.Settings, body); };
        if (screen == null)
        {
            string status = model.Starting ? "正在连接…" : "启动 GlazeWM";
            int length = StripPlan.OfflineLength(available, side);
            var line = Row(new DirectionGlyph(Direction.Horizontal, colors.Accent));
            if (length > 32)
            {
                line.Children.Add(Label(status, colors.Text, 13, true).Space(9));
                line.Children.Add(Symbol("\uE70E", colors.Muted, 10).Space(9));
            }
            body.Children.Add(StripButton(line, status, b => open(Tab.Settings, b),
                length, cross, "GlazeWM 尚未连接，点击查看启动选项"));
            return body;
        }

        bool paused = model.State!.Paused;
        var modes = model.State.Modes;
        var plan = StripPlan.Fit(screen, _prefs, model.IsPreview, available, side, !paused && modes.Length != 0, paused);
        var current = screen.Current;
        void View(FrameworkElement trigger) => open(paused ? Tab.Settings : Tab.Workspaces, trigger);
        void Do(Command command) => model.Dispatch(screen, command);
        string detail = $"工作区 {current.Title} · {current.WindowCount} 个窗口\n" +
            (paused ? "窗口管理已暂停" : TileVisual.Description(current));
        if (plan.LauncherLength > 0)
        {
            var single = Axis(Label(model.IsPreview ? "预" : current.Number.ToString(), colors.OnAccent, 13, true));
            single.MaxWidth = (side ? cross : plan.LauncherLength) - 4;
            if (plan.LauncherLength >= (side ? 48 : 58))
                single.Children.Add(Along(paused ? Symbol("\uE769", colors.OnAccent) :
                    TileVisual.Icon(current, colors.OnAccent), 5));
            body.Children.Add(StripButton(single, detail, View, plan.Length, cross, detail, colors.Accent));
            return body;
        }

        if (model.IsPreview)
        {
            var badge = Label(side && cross < 26 ? "预" : "预览", colors.Warning, 12, true);
            body.Children.Add(StripButton(badge, "退出预览", _ => model.TogglePreview(),
                plan.PreviewLength, cross, "模拟数据 · 点击退出预览"));
        }

        var workspaces = Axis();
        for (int slot = 0; slot < plan.Shown.Length; slot++)
        {
            int index = plan.Shown[slot];
            var ws = screen.Workspaces[index];
            bool selected = index == screen.Active;
            int length = plan.Lengths[slot];
            var ink = selected ? colors.OnAccent : ws.WindowCount > 0 ? colors.Text : colors.Muted;
            var text = Label(StripPlan.Name(_prefs, ws), ink, 13, selected || ws.WindowCount > 0);
            text.Measure(new Size(double.PositiveInfinity, 32));
            text.MaxWidth = side ? cross - 4 : length - 5;
            if (text.DesiredSize.Width > text.MaxWidth) text.Text = ws.Number.ToString();
            text.HorizontalAlignment = HorizontalAlignment.Center;
            var mark = new Grid { Height = side ? length - 2 : cross, Width = side ? cross : length - 2 };
            mark.Children.Add(text);
            if (!selected && ws.WindowCount > 0)
            {
                var dot = Dot(colors.Accent, 3).Space(0, 0, 0, mark.Height < 28 ? 0 : 3);
                if (mark.Height < 28) text.Margin = new(0, 0, 0, 3);
                dot.VerticalAlignment = VerticalAlignment.Bottom;
                mark.Children.Add(dot);
            }
            string hint = $"工作区 {ws.Title} · {ws.WindowCount} 个窗口";
            string action = paused ? "点击查看恢复选项" : selected ? "点击查看所有工作区" :
                current.HasWindow ? "点击切换 · Shift + 点击移入当前窗口" : "点击切换 · 滚轮浏览";
            var target = StripButton(mark, hint, button =>
            {
                if (paused || selected) View(button);
                else if (Keyboard.Modifiers == ModifierKeys.Shift) Do(new(Operation.Move, ws.Name));
                else Do(new(Operation.Workspace, ws.Name));
            }, length - 2, cross, hint + "\n" + action, selected ? colors.Accent : null);
            workspaces.Children.Add(Along(target, 1, 1));
        }
        if (!paused && plan.Visible.Length > 1)
            Wheel(workspaces, step =>
            {
                int n = plan.Visible.Length;
                int slot = (Array.IndexOf(plan.Visible, screen.Active) + step + n) % n;
                Do(new(Operation.Workspace, screen.Workspaces[plan.Visible[slot]].Name));
            });
        body.Children.Add(workspaces);
        body.Children.Add(Separator(colors, side));

        string caption = paused ? "暂停" : TileVisual.Caption(current);
        var tile = Axis(paused ? Symbol("\uE769", colors.Warning, 16) : TileVisual.Icon(current, colors.Accent));
        if (plan.DirectionLength > 32)
        {
            var text = Label(caption, colors.Text, side ? 11 : 13, true);
            text.HorizontalAlignment = HorizontalAlignment.Center;
            text.Measure(new Size(double.PositiveInfinity, 24));
            if (text.DesiredSize.Width <= (side ? cross - 2 : plan.DirectionLength - 28))
                tile.Children.Add(Along(text, side ? 2 : 7));
        }
        string tip = paused ? "已暂停 · 点击恢复窗口管理" : TileVisual.Description(current) + "\n" +
            (current.CanSplit ? "点击切换方向 · 上滚水平排列，下滚垂直排列" : "点击查看窗口操作");
        var direction = StripButton(tile, paused ? "恢复窗口管理" : $"平铺方向 {caption}", b =>
        {
            if (paused) Do(new(Operation.Pause));
            else if (current.CanSplit) Do(new(Operation.ToggleDirection));
            else View(b);
        }, plan.DirectionLength, cross, tip);
        if (!paused && current.CanSplit)
            Wheel(direction, step => Do(new(step < 0 ? Operation.Horizontal : Operation.Vertical)));
        body.Children.Add(direction);

        if (plan.ModeLength > 0)
        {
            var mode = modes[^1];
            var label = mode.Name == "resize" ? "调整大小" : mode.Label;
            FrameworkElement content = plan.ModeLength > 30 ? Label(label, colors.Warning, 12, true, 52) :
                Symbol("\uE8A9", colors.Warning, 16);
            body.Children.Add(StripButton(content, $"退出模式 {label}",
                _ => Do(new(Operation.ExitMode, mode.Name)), plan.ModeLength, cross,
                $"快捷键模式 · {label}\n点击退出此模式"));
        }
        if (plan.MoreLength > 0)
            body.Children.Add(StripButton(Symbol("\uE712", colors.Muted, 16), "更多选项",
                b => open(Tab.Settings, b), plan.MoreLength, cross, "设置与更多操作"));
        return body;
    }

    private StackPanel Axis(params UIElement[] items) => bar.Vertical ? Column(items) : Row(items);

    private T Along<T>(T child, int before, int after = 0) where T : FrameworkElement =>
        bar.Vertical ? child.Space(0, before, 0, after) : child.Space(before, 0, after);

    private Button StripButton(UIElement content, string name, Action<Button> action, double length,
        double thickness, string tip, Brush? background = null)
    {
        var button = Button(content, name, action, bar.Vertical ? thickness : length,
            bar.Vertical ? length : thickness, background, tip);
        button.ToolTip = TaskbarTip.Create(button, tip, colors, bar);
        return button;
    }

    private static void Wheel(UIElement target, Action<int> action)
    {
        int accumulated = 0;
        target.PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            accumulated += e.Delta;
            if (Math.Abs(accumulated) < Mouse.MouseWheelDeltaForOneLine) return;
            action(-Math.Sign(accumulated));
            accumulated = 0;
        };
    }
}
