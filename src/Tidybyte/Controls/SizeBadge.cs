using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Tidybyte.Engine.Fs;

namespace Tidybyte.Controls;

public sealed class SizeBadge : Control
{
    public static readonly DependencyProperty BytesProperty =
        DependencyProperty.Register(nameof(Bytes), typeof(long), typeof(SizeBadge),
            new FrameworkPropertyMetadata(0L, FrameworkPropertyMetadataOptions.AffectsRender));

    public long Bytes
    {
        get => (long)GetValue(BytesProperty);
        set => SetValue(BytesProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var fg = TryFindResource("FgPrimaryBrush") as Brush ?? Brushes.White;
        var text = Sizing.Humanize(Bytes);
        var tf = new Typeface("Segoe UI");
        var ft = new FormattedText(text,
            System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            tf, 13, fg, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        ft.SetFontWeight(FontWeights.Medium);
        dc.DrawText(ft, new Point(0, 0));
    }
}
