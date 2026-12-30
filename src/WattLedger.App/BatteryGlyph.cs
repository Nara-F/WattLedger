using System.Windows;
using System.Windows.Media;

namespace WattLedger.App;

public sealed class BatteryGlyph : FrameworkElement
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

    private Brush ColorFor(string key) => (Brush)FindResource(key);

    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);
        context.PushTransform(new ScaleTransform(ActualWidth / 68, ActualHeight / 36));
        var edge = ColorFor("MutedBrush");
        context.DrawRoundedRectangle(null, new Pen(edge, 2), new Rect(1, 1, 60, 34), 9, 9);
        context.DrawRoundedRectangle(edge, null, new Rect(64, 12, 4, 12), 2, 2);
        if (_level is > 0)
        {
            var fill = ColorFor(_level <= 15 && !_charging ? "RedBrush" : "BatteryFillBrush");
            var bar = new Rect(5, 5, Math.Max(2, 52 * _level.Value / 100d), 26);
            context.DrawRoundedRectangle(fill, null, bar, 5, 5);
        }
        if (_charging) context.DrawGeometry(ColorFor("TextBrush"), null, Lightning);
        context.Pop();
    }
}
