using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace WattLedger.Linux;

internal sealed class BatteryGlyph : Control
{
    private static readonly Geometry Lightning = Geometry.Parse("M33 6 L21 20 H29 L27 31 L41 15 H33 Z");
    private int? _level;
    private bool _charging;

    public void Update(int? level, bool charging)
    {
        level = level is >= 0 and <= 100 ? level : null;
        if (_level == level && _charging == charging) return;
        _level = level;
        _charging = charging;
        InvalidateVisual();
    }

    private static IBrush ColorFor(string key) => ThemeResources.Brush(key);

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        using var scale = context.PushTransform(Matrix.CreateScale(Bounds.Width / 68, Bounds.Height / 36));
        var edge = ColorFor("MutedBrush");
        context.DrawRectangle(null, new Pen(edge, 2), new RoundedRect(new Rect(1, 1, 60, 34), 9));
        context.DrawRectangle(edge, null, new RoundedRect(new Rect(64, 12, 4, 12), 2));
        if (_level is > 0)
        {
            var fill = ColorFor(_level <= 15 && !_charging ? "RedBrush" : "BatteryFillBrush");
            var bar = new Rect(5, 5, Math.Max(2, 52 * _level.Value / 100d), 26);
            context.DrawRectangle(fill, null, new RoundedRect(bar, 5));
        }
        if (_charging) context.DrawGeometry(ColorFor("TextBrush"), null, Lightning);
    }
}
