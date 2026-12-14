using System.Globalization;
using System.Windows;
using System.Windows.Data;
using Tidybyte.App;

namespace Tidybyte.Views;

public partial class AppShellView : System.Windows.Window
{
    public AppShellView()
    {
        InitializeComponent();
        // Theme switched while running: repaint the Windows title bar to match.
        Tidybyte.App.ThemeManager.Applied += PaintTitleBar;
        Closed += (_, _) => Tidybyte.App.ThemeManager.Applied -= PaintTitleBar;
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWA_CAPTION_COLOR = 35;
    private const int DWMWA_TEXT_COLOR = 36;

    /// <summary>Paint the Windows title bar in the app's own colours instead of default white.</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        PaintTitleBar();
    }

    private void PaintTitleBar()
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var bg = TryFindResource("BgBase") is System.Windows.Media.Color c ? c : System.Windows.Media.Colors.Black;
        var fg = TryFindResource("FgPrimary") is System.Windows.Media.Color f ? f : System.Windows.Media.Colors.White;
        int dark = (bg.R + bg.G + bg.B) / 3 < 128 ? 1 : 0;
        int caption = bg.R | (bg.G << 8) | (bg.B << 16);   // COLORREF is 0x00BBGGRR
        int text = fg.R | (fg.G << 8) | (fg.B << 16);
        try
        {
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref caption, sizeof(int));
            DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref caption, sizeof(int));
            DwmSetWindowAttribute(hwnd, DWMWA_TEXT_COLOR, ref text, sizeof(int));
        }
        catch { /* older Windows: keep the default frame */ }
    }
}

public sealed class TabVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not ShellTab tab || parameter is not string target) return Visibility.Collapsed;
        return string.Equals(tab.ToString(), target, StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Two-way: nav item is checked when its tab is current; checking it switches tab.</summary>
public sealed class TabCheckedConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is ShellTab tab && parameter is string s
           && string.Equals(tab.ToString(), s, StringComparison.OrdinalIgnoreCase);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true && parameter is string s && Enum.TryParse<ShellTab>(s, true, out var t)
            ? t : Binding.DoNothing;
}
