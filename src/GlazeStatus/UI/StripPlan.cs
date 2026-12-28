using GlazeStatus.GlazeWM;

namespace GlazeStatus.UI;

internal sealed record StripPlan(int[] Visible, int[] Shown, int[] Lengths, int DirectionLength,
    int MoreLength, int PreviewLength, int ModeLength, int LauncherLength)
{
    public const int SeparatorLength = 13;
    public int Length => LauncherLength > 0 ? LauncherLength : Lengths.Sum() + DirectionLength +
        SeparatorLength + MoreLength + PreviewLength + ModeLength;

    public static int OfflineLength(int available, bool vertical) => !vertical && available >= 156 ? 156 : 32;
    public static string Name(Preferences prefs, Workspace ws) => prefs.Numbered ? ws.Number.ToString() : ws.Label;

    public static StripPlan Fit(MonitorState screen, Preferences prefs, bool preview, int available,
        bool vertical = false, bool mode = false, bool paused = false)
    {
        int[] visible = Enumerable.Range(0, screen.Workspaces.Length).Where(i => !prefs.HideEmpty ||
            i == screen.Active || screen.Workspaces[i].WindowCount > 0).ToArray();
        int badge = preview ? (vertical ? 32 : 46) : 0;
        int budget = available - SeparatorLength - badge;
        const int minDirection = 32, minSpace = 23;
        if (budget < minDirection + minSpace)
            return new(visible, [], [], 0, 0, 0, 0, Math.Clamp(available, 0, vertical ? 54 : 70));

        int[] wanted = visible.Select(i =>
        {
            if (vertical) return prefs.Compact ? 26 : 32;
            string name = Name(prefs, screen.Workspaces[i]);
            int estimate = name.Take(12).Sum(c => c switch
            {
                'I' or 'i' or 'l' => 4, >= '\u2e80' => 14, 'W' or 'M' => 12, _ => 8
            });
            return Math.Clamp(estimate + 14, prefs.Compact ? 25 : 31, prefs.Compact ? 48 : 88);
        }).ToArray();

        int modeWidth = mode && budget >= minSpace + minDirection + 30 ? 30 : 0;
        int room = budget - minDirection - modeWidth;
        // Keep as many neighboring workspaces as possible, centered on the
        // current one. The wheel and menu can always reach the entire list.
        int count = Math.Min(visible.Length, room / minSpace);
        int first = Math.Clamp(Array.IndexOf(visible, screen.Active) - count / 2, 0, visible.Length - count);
        var shown = visible[first..(first + count)];
        var lengths = wanted[first..(first + count)];
        if (lengths.Sum() > room)
            lengths = lengths.Select(width => Math.Min(width, room / count)).ToArray();

        int remaining = budget - lengths.Sum() - modeWidth;
        if (modeWidth > 0 && !vertical && !prefs.Compact && remaining >= minDirection + 34)
        {
            modeWidth += 34;
            remaining -= 34;
        }
        // Only non-direction states such as floating or paused have a caption.
        int expanded = vertical ? 50 : 68;
        bool showStatus = (paused || !screen.Current.CanSplit) && !prefs.Compact && remaining >= expanded;
        int direction = showStatus ? expanded : minDirection;
        int more = !prefs.Compact && remaining - direction >= 30 ? 30 : 0;
        return new(visible, shown, lengths, direction, more, badge, modeWidth, 0);
    }
}
