using GlazeStatus.GlazeWM;
using GlazeStatus.UI;

namespace GlazeStatus.Tests;

internal static partial class Tests
{
    private static void StripPlanTests()
    {
        var sample = Preview.Create().Focused;
        var wide = StripPlan.Fit(sample, new(), false, 800);
        Check(wide.Visible.Length == 9 && wide.Shown.Length == 9 && wide.DirectionLength == 32 &&
            wide.MoreLength > 0 && wide.Length == 354, "nine workspaces, icon-only direction and settings");
        Check(StripPlan.Fit(sample, new(), false, 800, vertical:true).DirectionLength == 32,
            "vertical taskbar reclaims caption height");
        Check(StripPlan.Fit(sample, new(), false, 800, paused:true).DirectionLength == 68,
            "pause label remains available");
        var floating = sample with { Workspaces = [sample.Current with { Kind = WindowKind.Floating }] };
        Check(StripPlan.Fit(floating, new(), false, 800).DirectionLength == 68,
            "non-tiling status remains readable");
        var compact = StripPlan.Fit(sample, new(Compact:true), false, 800);
        Check(compact.Length == 270 && compact.MoreLength == 0 && compact.DirectionLength == 32,
            "compact mode keeps all workspaces and one icon");
        Check(StripPlan.Fit(sample, new(HideEmpty:true), false, 800).Visible.SequenceEqual([0, 1, 3, 6]),
            "hidden empties excluded from wheel order");
        Check(StripPlan.Fit(sample, new(), false, 100, false, true).ModeLength == 30 &&
            StripPlan.Fit(sample, new(), false, 800, false, true).ModeLength == 64,
            "active shortcut mode prioritizes a small exit button");
        Check(StripPlan.OfflineLength(155, false) == 32 && StripPlan.OfflineLength(156, false) == 156 &&
            StripPlan.OfflineLength(512, true) == 32, "offline launcher fits both axes");

        var rng = new Random(8);
        int cases = 0;
        foreach (bool compactMode in new[] { false, true })
        foreach (bool side in new[] { false, true })
        foreach (bool preview in new[] { false, true })
        foreach (bool mode in new[] { false, true })
        foreach (bool hideEmpty in new[] { false, true })
        for (int budget = 32; budget < 830; budget++)
        {
            var prefs = new Preferences(Compact:compactMode, HideEmpty:hideEmpty);
            var screen = sample with { Active = rng.Next(sample.Workspaces.Length) };
            var plan = StripPlan.Fit(screen, prefs, preview, budget, side, mode);
            if (plan.Length > budget || plan.Length < 32 ||
                plan.Shown.Length != plan.Lengths.Length || plan.Lengths.Any(width => width < 23) ||
                !plan.Visible.Contains(screen.Active) ||
                (plan.LauncherLength == 0 && (!plan.Shown.Contains(screen.Active) || plan.DirectionLength != 32)) ||
                (compactMode && plan.MoreLength > 0))
                throw new Exception($"Bad taskbar fit: {plan} at {budget}");
            cases++;
        }
        Check(true, $"{cases:N0} strip sizes preserve current workspace and direction within budget");
    }
}
