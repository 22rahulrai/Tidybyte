using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using ThemeMode = Tidybyte.Settings.ThemeMode;

namespace Tidybyte.App;

/// <summary>
/// Switches the palette while the app runs. Every brush points at its colour through
/// DynamicResource, so swapping the colour values repaints the whole app at once: no restart.
/// "Follow system" reads Windows' app mode and keeps following it if the user changes it.
/// </summary>
public static class ThemeManager
{
    private static Dictionary<object, object>? _dark;
    private static ResourceDictionary? _light;
    private static ThemeMode _mode = ThemeMode.System;
    private static bool _listening;

    /// <summary>Raised after colours change, so windows can repaint their title bars.</summary>
    public static event Action? Applied;

    public static bool IsDark { get; private set; } = true;

    public static void Apply(ThemeMode mode)
    {
        var app = Application.Current;
        if (app is null) return;
        _mode = mode;

        _light ??= new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Resources/ThemeLight.xaml", UriKind.Absolute),
        };
        // Remember the dark values once: the light file names exactly the keys that change.
        _dark ??= _light.Keys.Cast<object>()
            .Where(k => app.TryFindResource(k) is Color)
            .ToDictionary(k => k, k => app.FindResource(k));

        var dark = mode switch
        {
            ThemeMode.Light => false,
            ThemeMode.Dark => true,
            _ => WindowsPrefersDark(),
        };
        foreach (var key in _light.Keys)
        {
            var value = dark ? _dark.GetValueOrDefault(key, _light[key]) : _light[key];
            app.Resources[key] = value;
            // Brushes resolve their colour once, when first used, so replace the brushes too.
            // Every view refers to brushes by key (DynamicResource), so new brushes repaint everything.
            if (value is Color c && key is string name && app.TryFindResource(BrushKeyFor(name)) is SolidColorBrush)
            {
                var brush = new SolidColorBrush(c);
                brush.Freeze();
                app.Resources[BrushKeyFor(name)] = brush;
            }
        }
        IsDark = dark;

        if (mode == ThemeMode.System && !_listening)
        {
            SystemEvents.UserPreferenceChanged += OnWindowsPreferenceChanged;
            _listening = true;
        }
        Applied?.Invoke();
    }

    /// <summary>Colour key → the brush built from it (BgBase → BgBaseBrush, MapC0 → MapSwatch0).</summary>
    private static string BrushKeyFor(string colorKey) =>
        colorKey.StartsWith("MapC", StringComparison.Ordinal) ? "MapSwatch" + colorKey[4..] : colorKey + "Brush";

    private static void OnWindowsPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General || _mode != ThemeMode.System) return;
        Application.Current?.Dispatcher.BeginInvoke(() => Apply(ThemeMode.System));
    }

    /// <summary>Windows Settings → Personalisation → Colours → "Choose your app mode".</summary>
    private static bool WindowsPrefersDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v ? v == 0 : true;
        }
        catch { return true; }
    }
}
