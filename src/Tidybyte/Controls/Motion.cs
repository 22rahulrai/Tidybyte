using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Tidybyte.Engine.Fs;

namespace Tidybyte.Controls;

/// <summary>
/// Moves a number toward a target a little every rendered frame, closing a fixed share of
/// the remaining gap each time (an exponential glide), and unhooks itself once it arrives.
/// A new target mid-glide just bends the path; there is no restart jump.
/// </summary>
internal sealed class FrameGlide
{
    private readonly Action<double> _apply;
    private readonly double _timeConstantMs;
    private readonly Func<double, double> _closeEnough;
    private double _value, _target;
    private TimeSpan _lastFrame;
    private bool _hooked;

    public FrameGlide(Action<double> apply, double timeConstantMs, Func<double, double> closeEnough)
    {
        _apply = apply;
        _timeConstantMs = timeConstantMs;
        _closeEnough = closeEnough;
    }

    public double Value => _value;

    public void JumpTo(double v)
    {
        Unhook();
        _value = _target = v;
        _apply(v);
    }

    public void GlideTo(double v)
    {
        _target = v;
        if (_hooked) return;
        _hooked = true;
        _lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (_lastFrame == TimeSpan.Zero) { _lastFrame = now; return; }
        var elapsed = (now - _lastFrame).TotalMilliseconds;
        _lastFrame = now;
        if (elapsed <= 0) return; // same frame reported twice

        _value += (_target - _value) * (1 - Math.Exp(-elapsed / _timeConstantMs));
        if (Math.Abs(_target - _value) <= _closeEnough(_target))
        {
            _value = _target;
            Unhook();
        }
        _apply(_value);
    }

    private void Unhook()
    {
        if (!_hooked) return;
        CompositionTarget.Rendering -= OnFrame;
        _hooked = false;
    }
}

/// <summary>
/// A byte total that climbs to each new value instead of jumping, so a live count reads as
/// one smooth rise. A smaller value means a fresh start, so it is shown at once; so is every
/// value when Windows animations are turned off.
/// </summary>
public sealed class CountUpBytes : TextBlock
{
    public static readonly DependencyProperty BytesProperty = DependencyProperty.Register(
        nameof(Bytes), typeof(long), typeof(CountUpBytes),
        new PropertyMetadata(0L, (d, e) => ((CountUpBytes)d).Retarget((long)e.NewValue)));

    public long Bytes { get => (long)GetValue(BytesProperty); set => SetValue(BytesProperty, value); }

    private readonly FrameGlide _glide;

    public CountUpBytes()
    {
        _glide = new FrameGlide(v => Text = Sizing.Humanize((long)Math.Round(v)),
            timeConstantMs: 110, closeEnough: target => Math.Max(0.5, Math.Abs(target) * 1e-4));
        _glide.JumpTo(0);
    }

    private void Retarget(long bytes)
    {
        if (!SystemParameters.ClientAreaAnimation || bytes < _glide.Value) _glide.JumpTo(bytes);
        else _glide.GlideTo(bytes);
    }
}

/// <summary>
/// A pill-shaped progress bar: a full-width track with a fill pill on top. The fill starts
/// as a round dot (as wide as the bar is tall) and stretches to the full width at 100 %,
/// gliding to each new <see cref="Fraction"/>.
/// </summary>
public sealed class SmoothBar : FrameworkElement
{
    public static readonly DependencyProperty FractionProperty = DependencyProperty.Register(
        nameof(Fraction), typeof(double), typeof(SmoothBar),
        new PropertyMetadata(0d, (d, e) => ((SmoothBar)d).Retarget((double)e.NewValue)));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(SmoothBar),
        new PropertyMetadata(null, (d, e) => ((SmoothBar)d)._fill.Background = (Brush?)e.NewValue));

    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(
        nameof(Track), typeof(Brush), typeof(SmoothBar),
        new PropertyMetadata(null, (d, e) => ((SmoothBar)d)._track.Background = (Brush?)e.NewValue));

    public double Fraction { get => (double)GetValue(FractionProperty); set => SetValue(FractionProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    private readonly Border _track = new();
    private readonly Border _fill = new(); // stretch: it takes exactly the rect it is arranged in
    private readonly VisualCollection _parts;
    private readonly FrameGlide _glide;
    private double _shown;

    public SmoothBar()
    {
        _parts = new VisualCollection(this) { _track, _fill };
        _glide = new FrameGlide(v => { _shown = v; InvalidateArrange(); },
            timeConstantMs: 95, closeEnough: _ => 0.001);
    }

    protected override int VisualChildrenCount => _parts.Count;
    protected override Visual GetVisualChild(int index) => _parts[index];

    private void Retarget(double fraction)
    {
        var to = double.IsNaN(fraction) ? 0 : Math.Clamp(fraction, 0, 1);
        if (!SystemParameters.ClientAreaAnimation || to < _glide.Value) _glide.JumpTo(to);
        else _glide.GlideTo(to);
    }

    protected override Size MeasureOverride(Size available)
    {
        _track.Measure(available);
        _fill.Measure(available);
        return new Size(0, 0); // takes the Width/Height it is given
    }

    protected override Size ArrangeOverride(Size size)
    {
        var round = new CornerRadius(size.Height / 2);
        _track.CornerRadius = round;
        _fill.CornerRadius = round;
        _track.Arrange(new Rect(size));

        // Below half a percent a dot would read as noise, so nothing is drawn.
        var visible = _shown >= 0.005 && size.Width > 0;
        _fill.Visibility = visible ? Visibility.Visible : Visibility.Hidden;
        var width = Math.Min(size.Width, size.Height + (size.Width - size.Height) * _shown);
        _fill.Arrange(new Rect(0, 0, visible ? Math.Max(0, width) : 0, size.Height));
        return size;
    }
}

/// <summary>One-shot entrance: fade in and rise a few pixels when the element becomes visible.</summary>
public static class Entrance
{
    public static readonly DependencyProperty RiseProperty = DependencyProperty.RegisterAttached(
        "Rise", typeof(bool), typeof(Entrance), new PropertyMetadata(false, OnRiseChanged));

    public static bool GetRise(DependencyObject d) => (bool)d.GetValue(RiseProperty);
    public static void SetRise(DependencyObject d, bool v) => d.SetValue(RiseProperty, v);

    private static void OnRiseChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe || e.NewValue is not true) return;
        fe.IsVisibleChanged += (_, args) =>
        {
            if (args.NewValue is not true || !SystemParameters.ClientAreaAnimation) return;
            var shift = new TranslateTransform(0, 14);
            fe.RenderTransform = shift;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            fe.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease });
            shift.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(360)) { EasingFunction = ease });
        };
    }
}

/// <summary>Lays children out left to right, each as wide as its share of the total Weight.</summary>
public sealed class WeightedStack : Panel
{
    public static readonly DependencyProperty WeightProperty = DependencyProperty.RegisterAttached(
        "Weight", typeof(double), typeof(WeightedStack),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsParentArrange));

    public static double GetWeight(DependencyObject d) => (double)d.GetValue(WeightProperty);
    public static void SetWeight(DependencyObject d, double v) => d.SetValue(WeightProperty, v);

    protected override Size MeasureOverride(Size available)
    {
        foreach (UIElement c in InternalChildren) c.Measure(available);
        return new Size(double.IsInfinity(available.Width) ? 0 : available.Width,
                        double.IsInfinity(available.Height) ? 0 : available.Height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double total = 0;
        foreach (UIElement c in InternalChildren) total += Math.Max(0, GetWeight(c));
        double x = 0;
        foreach (UIElement c in InternalChildren)
        {
            var w = total <= 0 ? 0 : final.Width * Math.Max(0, GetWeight(c)) / total;
            c.Arrange(new Rect(x, 0, w, final.Height));
            x += w;
        }
        return final;
    }
}

/// <summary>
/// True capsule: corner radius = half the rendered height, kept in sync on resize.
/// (WPF doesn't clamp an oversized CornerRadius the way CSS does; 999 draws an ellipse.)
/// </summary>
public static class Capsule
{
    public static readonly DependencyProperty OnProperty = DependencyProperty.RegisterAttached(
        "On", typeof(bool), typeof(Capsule), new PropertyMetadata(false, OnChanged));

    public static bool GetOn(DependencyObject d) => (bool)d.GetValue(OnProperty);
    public static void SetOn(DependencyObject d, bool v) => d.SetValue(OnProperty, v);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Border b || e.NewValue is not true) return;
        void Fit() => b.CornerRadius = new CornerRadius(Math.Max(0, b.ActualHeight / 2));
        b.SizeChanged += (_, _) => Fit();
        Fit();
    }
}

/// <summary>Small confirmation pop (scale + fade) each time the element turns visible.</summary>
public static class Pop
{
    public static readonly DependencyProperty OnProperty = DependencyProperty.RegisterAttached(
        "On", typeof(bool), typeof(Pop), new PropertyMetadata(false, OnChanged));

    public static bool GetOn(DependencyObject d) => (bool)d.GetValue(OnProperty);
    public static void SetOn(DependencyObject d, bool v) => d.SetValue(OnProperty, v);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe || e.NewValue is not true) return;
        fe.RenderTransformOrigin = new Point(0.5, 0.5);
        fe.IsVisibleChanged += (_, args) =>
        {
            if (args.NewValue is not true || !SystemParameters.ClientAreaAnimation) return;
            var scale = new ScaleTransform(0.55, 0.55);
            fe.RenderTransform = scale;
            var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 };
            var grow = new DoubleAnimation(0.55, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            fe.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        };
    }
}
