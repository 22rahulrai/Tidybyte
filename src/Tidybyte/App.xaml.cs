using System.Windows;

namespace Tidybyte.App;

public partial class AppEntry : Application
{
    public string? RulesDirOverride { get; set; }
    public bool Demo { get; set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.ToString(), "Tidybyte — unhandled error",
                MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                MessageBox.Show(ex.ToString(), "Tidybyte — fatal",
                    MessageBoxButton.OK, MessageBoxImage.Error);
        };

        // v1 ships dark only. v2 restores the choice: ThemeManager.Apply(UserSettings.Load().Theme);
        // See docs/v2-theme-option.md.
        ThemeManager.Apply(Tidybyte.Settings.ThemeMode.Dark);

        var shell = new AppShell(RulesDirOverride, Demo);
        var win = new Views.AppShellView { DataContext = shell };
        win.Show();
    }

}
