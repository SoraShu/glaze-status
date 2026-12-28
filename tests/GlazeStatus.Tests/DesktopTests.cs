using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using GlazeStatus.GlazeWM;
using GlazeStatus.Shell;
using GlazeStatus.UI;

namespace GlazeStatus.Tests;

internal static partial class Tests
{
    [DllImport("user32.dll")]
    private static extern nint WindowFromPoint(Native.Point point);

    private static ForegroundCheck _focus = null!;

    private static void DesktopTest(bool sides, bool liveSwitch)
    {
        using var focus = new ForegroundCheck();
        _focus = focus;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Exception? failure = null;
        app.Startup += async (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(".local");
                if (liveSwitch) await VerifyLiveControlsAsync();
                else if (sides) await VerifySidesAsync();
                else await VerifyOnDesktop();
            }
            catch (Exception ex) { failure = ex; }
            finally { app.Shutdown(); }
        };
        app.Run();
        if (failure != null) throw new Exception("Desktop check failed", failure);
    }

    private static async Task VerifyOnDesktop()
    {
        var bars = await Task.Run(TaskbarProbe.Scan);
        var bar = bars.First(b => b.Primary);
        await VerifyTaskbarRefreshAsync(bar);
        if (bar.Vertical)
        {
            await VerifyVerticalStripAsync(bar, new(), "native-side");
            return;
        }
        using var model = new StatusModel(new(), preview:true);
        var colors = new Palette(model.Preferences.IsDark());
        var previous = Native.GetForegroundWindow();
        var flyout = new Flyout(model, () => { });
        using var host = new TaskbarHost(bar, model, (current, tab, trigger) => flyout.Show(tab, current, trigger, colors));
        Check(host.Update(bar, colors, true), "embedded");
        model.Changed += () => host.Update(bar, colors, true);
        await Task.Delay(450);
        Check(host.Valid, "actual Explorer parent");
        Check(Native.GetWindowRect(host.Handle, out var rect), "child bounds");
        Console.WriteLine($"Child: {host.Handle}  x={rect.Left} y={rect.Top} w={rect.Width} h={rect.Height}  WPF: {host.Root.ActualWidth}x{host.Root.ActualHeight}");
        Capture("taskbar-preview", rect.Left, rect.Top - 6, rect.Width + 6, rect.Height + 12);
        Check(_focus.Unchanged(previous), "no focus theft on show");
        var scan = (await Task.Run(TaskbarProbe.Scan)).First(b => b.Primary);
        Check(host.Update(scan, colors, false), "second UIA scan after attach");
        Native.GetWindowRect(host.Handle, out var second);
        Check(rect.Left == second.Left && rect.Width == second.Width, "stable after rescan");
        var buttons = Descendants<Button>(host.Root).ToArray();
        Check(buttons.Length == 12, "preview, nine workspaces, direction and menu");
        await VerifyTipsAsync(host, "normal", "工作区 1 ", "平铺方向 ", "更多选项");
        Button Press(string name)
        {
            var item = Descendants<Button>(host.Root).Single(b => AutomationProperties.GetName(b).StartsWith(name));
            item.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            return item;
        }
        VerifyIconButtons(host.Root, 1, "horizontal");
        Press("平铺方向 水平排列");
        Check(model.State!.Focused.Current.Direction == Direction.Vertical, "click switches to vertical");
        await Task.Delay(90);
        VerifyIconButtons(host.Root, 1, "vertical");
        Check(Native.GetWindowRect(host.Handle, out var afterToggle) && rect.Equals(afterToggle),
            "switching direction leaves strip bounds unchanged");
        Capture("vertical-split", rect.Left, rect.Top - 6, rect.Width, rect.Height + 12);
        void WheelAt(string prefix, int delta)
        {
            var target = Descendants<Button>(host.Root).Single(b => AutomationProperties.GetName(b).StartsWith(prefix));
            var wheel = new System.Windows.Input.MouseWheelEventArgs(
                System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, delta)
            { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseWheelEvent };
            target.RaiseEvent(wheel);
            Check(wheel.Handled, "wheel on " + prefix);
        }
        WheelAt("平铺方向 ", 60);
        Check(model.State.Focused.Current.Direction == Direction.Vertical, "partial wheel waits");
        WheelAt("平铺方向 ", 60);
        Check(model.State.Focused.Current.Direction == Direction.Horizontal, "wheel up sets horizontal");
        await Task.Delay(50);
        WheelAt("平铺方向 ", -120);
        Check(model.State.Focused.Current.Direction == Direction.Vertical, "wheel down sets vertical");
        await Task.Delay(50);
        WheelAt("工作区 1 ", 120);
        Check(model.State.Focused.Active == 8, "cycle backwards wraps to last workspace");
        await Task.Delay(50);
        WheelAt("工作区 9 ", -120);
        Check(model.State.Focused.Active == 0, "cycle forwards wraps to first workspace");
        await Task.Delay(60);
        var button = Descendants<Button>(host.Root).First(b => AutomationProperties.GetName(b).StartsWith("工作区 2 "));
        var point = button.PointToScreen(new Point(button.ActualWidth / 2, button.ActualHeight / 2));
        Check(WindowFromPoint(new() { X = (int)point.X, Y = (int)point.Y }) == host.Handle, "widget receives input");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(model.State.Focused.Active == 1, "switch preview workspace");
        await Task.Delay(70);
        var anchor = Press("工作区 2 ");
        try
        {
            async Task VerifyPanel(Tab tab, string image)
            {
                await Task.Delay(160);
                Check(flyout.IsOpen && flyout.Current == tab, image + " open");
                CheckAnchor(flyout, anchor, bar, rect, image);
                Check(_focus.Unchanged(previous), "flyout does not take focus");
                Render(flyout.Root, image);
            }
            void Click(string name)
            {
                var target = Descendants<Button>(flyout.Root).Single(b => AutomationProperties.GetName(b).StartsWith(name));
                target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            await VerifyPanel(Tab.Workspaces, "workspaces");
            VerifyIconButtons(flyout.Root, 2, "direction choices");
            Click("水平排列");
            Check(!flyout.IsOpen && model.State.Focused.Current.Direction == Direction.Horizontal, "direction choice");
            await Task.Delay(60);
            anchor = Press("工作区 2 ");
            await VerifyPanel(Tab.Workspaces, "workspaces-2");
            Click("设置");
            await VerifyPanel(Tab.Settings, "settings-from-workspaces");
            flyout.Close();
            anchor = Press("更多选项");
            await VerifyPanel(Tab.Settings, "settings");
            flyout.Refresh(new Palette(true));
            await VerifyPanel(Tab.Settings, "dark");
            Click("退出预览");
            await Task.Delay(50);
            Check(model.State == null && !flyout.IsOpen, "leave preview");
            await VerifyTipsAsync(host, "offline", "启动 GlazeWM");
            anchor = Press("启动 GlazeWM");
            await VerifyPanel(Tab.Settings, "offline");
            flyout.Close();
            model.TogglePreview();
            var plan = new Strip(model, colors, bar, (_, _) => { });
            foreach (int width in new[] { 32, 80, 152, 206, 295, 346, 480, 685, 980 })
            {
                var content = plan.Create(model.State!.Focused, width, 32);
                content.Measure(new Size(double.PositiveInfinity, 32));
                Check(content.DesiredSize.Width <= width && content.DesiredSize.Height <= 32,
                    "WPF content fits " + width + " pixels");
            }
        }
        finally { flyout.Close(); }
        host.Dispose();
        await VerifyCompactAsync(bar, colors);
    }

    private static void CheckAnchor(Flyout flyout, Button anchor, TaskbarInfo bar, Native.Rect rect, string name)
    {
        var pos = flyout.Root.PointToScreen(new Point(0,0));
        var end = flyout.Root.PointToScreen(new Point(flyout.Root.ActualWidth, flyout.Root.ActualHeight));
        double center = anchor.PointToScreen(new Point(anchor.ActualWidth/2, 0)).X;
        double expected = Math.Clamp(center - (end.X - pos.X)/2, bar.Info.Screen.Left, bar.Info.Screen.Right - (end.X - pos.X));
        Console.WriteLine($"{name}: trigger={center}, popup={pos.X}..{end.X}, expected left={expected}");
        Check(Math.Abs(pos.X - expected) <= 1.5, name + " centered on trigger or clamped to monitor");
        double offset = bar.OpensForward ? pos.Y - rect.Bottom : rect.Top - end.Y;
        Check(pos.Y >= bar.Info.Screen.Top && Math.Abs(offset) <= 1.5, "panel directly beside taskbar");
    }

    private static async Task VerifyCompactAsync(TaskbarInfo bar, Palette colors)
    {
        using var compact = new StatusModel(new(Compact:true, Position:Anchor.Right), preview:true);
        var flyout = new Flyout(compact, () => { });
        using var host = new TaskbarHost(bar, compact, (b, tab, item) => flyout.Show(tab, b, item, colors));
        compact.Changed += () => host.Update(bar, colors, true);
        Check(host.Update(bar, colors, true), "compact attached");
        await Task.Delay(220);
        Check(Native.GetWindowRect(host.Handle, out var rect), "compact bounds");
        Capture("compact", rect.Left, rect.Top - 6, rect.Width, rect.Height + 12);
        try
        {
            Check(Descendants<Button>(host.Root).Count() == 11, "compact strip omits the more button");
            VerifyIconButtons(host.Root, 1, "compact");
            await VerifyTipsAsync(host, "compact", "工作区 1 ", "平铺方向 ");
            await VerifyTipRefreshAsync(host, compact, bar, colors);
            var target = Descendants<Button>(host.Root).Single(b => AutomationProperties.GetName(b).StartsWith("工作区 1 "));
            target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(140);
            Check(flyout.IsOpen && flyout.Current == Tab.Workspaces, "compact workspace menu");
            CheckAnchor(flyout, target, bar, rect, "compact workspace");
            flyout.Close();
            compact.Dispatch(compact.State!.Focused, new(Operation.Pause));
            await Task.Delay(60);
            var resume = Descendants<Button>(host.Root).Single(b => AutomationProperties.GetName(b) == "恢复窗口管理");
            resume.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!compact.State.Paused, "paused strip offers one-click resume");
        }
        finally { flyout.Close(); }
    }

    private static void VerifyIconButtons(DependencyObject root, int count, string name)
    {
        var buttons = Descendants<Button>(root).Where(b => Descendants<DirectionGlyph>(b).Any()).ToArray();
        Check(buttons.Length == count && buttons.All(b =>
            !Descendants<TextBlock>(b).Any() && b.ToolTip != null &&
            !string.IsNullOrWhiteSpace(AutomationProperties.GetName(b))),
            name + " icons have no visible captions and retain tooltips and accessible names");
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T item) yield return item;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }

    private static void Render(FrameworkElement element, string name)
    {
        var image = new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)Math.Ceiling(element.ActualWidth),(int)Math.Ceiling(element.ActualHeight),
            96, 96, PixelFormats.Pbgra32);
        image.Render(element);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
        using var file = File.Create(Path.Combine(".local", name + ".png"));
        encoder.Save(file);
    }

    private static void Capture(string name, int x, int y, int width, int height)
    {
        Directory.CreateDirectory(".local");
        using var bitmap = new System.Drawing.Bitmap(width, height);
        using var g = System.Drawing.Graphics.FromImage(bitmap);
        g.CopyFromScreen(x, y, 0, 0, new System.Drawing.Size(width, height));
        bitmap.Save(Path.Combine(".local", name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
    }
}
