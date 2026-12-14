using System.Globalization;
using System.Windows.Controls;
using System.Windows.Data;
using Tidybyte.Settings;

namespace Tidybyte.Views;

public partial class SettingsView : UserControl
{
    public SettingsView() { InitializeComponent(); }

    // Binding has already written the new value; store it straight away.
    private void Persist(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is UserSettings s)
        {
            try { s.Save(); } catch { /* disk full / locked: keep running with in-memory value */ }
        }
    }

    private void OpenDataFolder(object sender, System.Windows.RoutedEventArgs e)
    {
        Tidybyte.Platform.Env.EnsureDataDir();
        Tidybyte.Platform.Native.RevealInExplorer(Tidybyte.Platform.Env.TidybyteData);
    }
}

/// <summary>Theme radio ↔ ThemeMode. Unused in v1; the v2 Theme card binds to it (docs/v2-theme-option.md).</summary>
public sealed class ThemeEnumConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not ThemeMode m || parameter is not string s) return false;
        return string.Equals(m.ToString(), s, StringComparison.OrdinalIgnoreCase);
    }
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is bool b && b && parameter is string s
            && Enum.TryParse<ThemeMode>(s, true, out var m)) return m;
        return Binding.DoNothing;
    }
}
