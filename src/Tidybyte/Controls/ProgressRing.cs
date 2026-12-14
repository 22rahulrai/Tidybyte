using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Tidybyte.Controls;

public sealed class ProgressRing : Control
{
    public static readonly DependencyProperty FractionProperty =
        DependencyProperty.Register(nameof(Fraction), typeof(double), typeof(ProgressRing),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Fraction
    {
        get => (double)GetValue(FractionProperty);
        set => SetValue(FractionProperty, Math.Max(0, Math.Min(1, value)));
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = Math.Min(ActualWidth, ActualHeight);
        if (w <= 0) return;
        var track = TryFindResource("BorderBrush") as Brush ?? Brushes.Gray;
        var accent = TryFindResource("AccentBrush") as Brush ?? Brushes.Teal;
        var cx = ActualWidth / 2; var cy = ActualHeight / 2;
        var r = w / 2 - 2;
        var trackPen = new Pen(track, 3);
        dc.DrawEllipse(null, trackPen, new Point(cx, cy), r, r);

        if (Fraction <= 0) return;
        var start = new Point(cx, cy - r);
        var angle = Fraction * 2 * Math.PI;
        var end = new Point(cx + Math.Sin(angle) * r, cy - Math.Cos(angle) * r);
        var seg = new ArcSegment(end, new Size(r, r), 0, Fraction > 0.5,
            SweepDirection.Clockwise, true);
        var fig = new PathFigure(start, new[] { seg }, false);
        var geom = new PathGeometry(new[] { fig });
        dc.DrawGeometry(null, new Pen(accent, 3), geom);
    }
}
