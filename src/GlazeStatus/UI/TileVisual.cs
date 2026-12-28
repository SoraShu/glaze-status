using System.Windows;
using System.Windows.Media;
using GlazeStatus.GlazeWM;
using static GlazeStatus.UI.Visuals;

namespace GlazeStatus.UI;

internal sealed class DirectionGlyph : FrameworkElement
{
    private readonly Direction _direction;
    private readonly Brush _ink;

    public DirectionGlyph(Direction direction, Brush ink, double width = 20, double height = 16)
    {
        Width = width;
        Height = height;
        _direction = direction;
        _ink = ink;
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Center;
    }

    protected override void OnRender(DrawingContext dc)
    {
        bool across = _direction == Direction.Horizontal;
        double w = across ? (ActualWidth - 2) / 2 : ActualWidth;
        double h = across ? ActualHeight : (ActualHeight - 2) / 2;
        dc.DrawRoundedRectangle(_ink, null, new Rect(0, 0, w, h), 1.6, 1.6);
        dc.PushOpacity(.54);
        dc.DrawRoundedRectangle(_ink, null, new Rect(across ? w + 2 : 0, across ? 0 : h + 2, w, h), 1.6, 1.6);
        dc.Pop();
    }
}

internal static class TileVisual
{
    public static string DirectionName(Direction direction) =>
        direction == Direction.Horizontal ? "水平排列" : "垂直排列";

    public static string Caption(Workspace ws) => ws.Kind switch
    {
        WindowKind.Floating => "浮动",
        WindowKind.Fullscreen => "全屏",
        WindowKind.Minimized => "最小化",
        _ when !ws.CanSplit => "未知",
        _ => DirectionName(ws.Direction)
    };

    public static string Description(Workspace ws) => ws.CanSplit
        ? (ws.Kind == WindowKind.Empty ? "空工作区" : "当前窗口") + " · " + Caption(ws)
        : Caption(ws) + "窗口";

    public static FrameworkElement Icon(Workspace ws, Brush ink) => ws.CanSplit
        ? new DirectionGlyph(ws.Direction, ink)
        : Symbol(ws.Kind switch
        {
            WindowKind.Floating => "\uE8A7", WindowKind.Fullscreen => "\uE740",
            WindowKind.Minimized => "\uE921", _ => "\uE9CE"
        }, ink, 16);
}
