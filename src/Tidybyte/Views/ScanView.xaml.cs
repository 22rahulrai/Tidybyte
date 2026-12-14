using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Tidybyte.App;

namespace Tidybyte.Views;

public partial class ScanView : UserControl
{
    private static readonly Duration In = TimeSpan.FromMilliseconds(260);
    private static readonly Duration Out = TimeSpan.FromMilliseconds(300);
    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };

    public ScanView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is INotifyPropertyChanged old) old.PropertyChanged -= OnVmChanged;
            if (e.NewValue is INotifyPropertyChanged now) now.PropertyChanged += OnVmChanged;
        };
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ScanWorkspace.Scanning) || sender is not ScanWorkspace vm) return;
        if (vm.Scanning) ShowScanScreen();
        else HideScanScreen();
    }

    /// <summary>The scan screen fades in over the page that's already there (a crossfade, not a cut).</summary>
    private void ShowScanScreen()
    {
        ScanScreen.Visibility = Visibility.Visible;
        if (!SystemParameters.ClientAreaAnimation)
        {
            ScanScreen.BeginAnimation(OpacityProperty, null);
            ScanScreen.Opacity = 1;
            return;
        }
        ScanScreen.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, In) { EasingFunction = Ease });
        var rise = new TranslateTransform(0, 18);
        ScanContent.RenderTransform = rise;
        rise.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(380)) { EasingFunction = Ease });
    }

    /// <summary>The scan screen fades away to reveal the fresh results, which start at the top.</summary>
    private void HideScanScreen()
    {
        Dispatcher.BeginInvoke(ResultsScroll.ScrollToTop, System.Windows.Threading.DispatcherPriority.Loaded);
        if (!SystemParameters.ClientAreaAnimation)
        {
            ScanScreen.BeginAnimation(OpacityProperty, null);
            ScanScreen.Visibility = Visibility.Collapsed;
            return;
        }
        var fade = new DoubleAnimation(0, Out) { EasingFunction = Ease };
        fade.Completed += (_, _) =>
        {
            // A new scan may have started during the fade; only hide if we're still done.
            if (DataContext is ScanWorkspace { Scanning: false }) ScanScreen.Visibility = Visibility.Collapsed;
        };
        ScanScreen.BeginAnimation(OpacityProperty, fade);
    }
}
