using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GlazeStatus.GlazeWM;
using GlazeStatus.Shell;
using GlazeStatus.UI;

namespace GlazeStatus.Tests;

internal static partial class Tests
{
    // Explicit opt-in. Exercise the same button handlers as a real click, on
    // a dormant workspace only, and return without touching any user window.
    private static async Task VerifyLiveControlsAsync()
    {
        using var model = new StatusModel(new());
        var errors = new List<string>();
        model.Error += errors.Add;
        model.Listen();
        async Task WaitFor(Func<Desktop, bool> predicate, string name)
        {
            for (int i = 0; i < 160; i++)
            {
                if (model.State is { } state && predicate(state))
                {
                    Check(true, name);
                    return;
                }
                await Task.Delay(20);
            }
            throw new Exception(name + " timed out. " + string.Join(" ", errors));
        }
        await WaitFor(s => !s.Paused, "live model online and not paused");
        var screen = model.State!.Focused;
        var original = screen.Current;
        var destination = screen.Workspaces.LastOrDefault(w => w.Subject == Guid.Empty && Commands.ValidName(w.Name))
            ?? throw new InvalidOperationException("Needs a dormant workspace.");
        if (!original.HasWindow || !Commands.ValidName(original.Name))
            throw new InvalidOperationException("Needs a non-empty restorable workspace.");
        var bar = (await Task.Run(TaskbarProbe.Scan)).First(b => model.Screen(b)?.Id == screen.Id);
        var colors = new Palette(model.Preferences.IsDark());
        using var host = new TaskbarHost(bar, model, (_, _, _) => { });
        Check(host.Update(bar, colors, true), "live strip attached");
        model.Changed += () => host.Update(bar, colors, true);
        await Task.Delay(180);
        void Click(string prefix)
        {
            var b = Descendants<Button>(host.Root).Single(item => AutomationProperties.GetName(item).StartsWith(prefix));
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        Check(model.State.Focused.Current == original && model.State.Focused.Id == screen.Id,
            "original workspace unchanged before exercise");
        Check(Native.GetWindowRect(host.Handle, out var rect), "live strip bounds");
        Capture("connected", rect.Left, rect.Top - 6, rect.Width, rect.Height + 12);
        try
        {
            Click($"工作区 {destination.Title} ·");
            await WaitFor(s => s.Focused.Current.Name == destination.Name, "button activated dormant workspace");
            var empty = model.State!.Focused.Current;
            Check(empty.CanSplit && empty.Kind == WindowKind.Empty, "GlazeWM exposed empty workspace as direction target");
            Click("平铺方向 ");
            await WaitFor(s => s.Focused.Current.Subject == empty.Subject &&
                s.Focused.Current.Direction != empty.Direction, "direction button changed real split direction");
            model.Dispatch(model.State.Focused, new(empty.Direction == Direction.Horizontal ? Operation.Horizontal : Operation.Vertical));
            await WaitFor(s => s.Focused.Current.Subject == empty.Subject &&
                s.Focused.Current.Direction == empty.Direction, "explicit direction restored on test workspace");
        }
        finally
        {
            if (model.State?.Focused.Current.Name == destination.Name)
            {
                model.Dispatch(model.State.Focused, new(Operation.Workspace, original.Name));
                await WaitFor(s => s.Focused.Current.Name == original.Name, "returned to original workspace");
            }
        }
        Check(model.State?.Focused.Current.Subject == original.Subject &&
            model.State.Focused.Current.Direction == original.Direction && errors.Count == 0,
            "original focused window and direction preserved without warnings");
    }
}
