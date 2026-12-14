using Tidybyte.Engine.Actions;
using Tidybyte.Engine.Rules;
using Tidybyte.Engine.Scanners;
using Tidybyte.Platform;
using Tidybyte.Settings;

namespace Tidybyte.App;

public enum ShellTab { Scan, SizeExplorer, Settings }

public sealed class AppShell : Observable
{
    public ScanWorkspace Scan { get; }
    public SizeExplorerWorkspace SizeExplorer { get; }
    public UserSettings Settings { get; }
    public IReadOnlyList<Rule> AllRules { get; }

    private ShellTab _tab = ShellTab.Scan;
    public ShellTab CurrentTab
    {
        get => _tab;
        set
        {
            if (!Set(ref _tab, value)) return;
            if (value == ShellTab.SizeExplorer) SizeExplorer.EnsureMapped();
        }
    }

    public RelayCommand ShowScanCommand { get; }
    public RelayCommand ShowSizeExplorerCommand { get; }
    public RelayCommand ShowSettingsCommand { get; }

    /// <summary>Sidebar drive click: jump to the cleanup view and scan that drive.</summary>
    public RelayCommand ScanDriveCommand { get; }

    public AppShell(string? rulesDirOverride = null, bool demo = false)
    {
        Env.EnsureDataDir();
        Settings = UserSettings.Load();

        var actions = new ActionRegistry();
        actions.Register(new DeleteFilesAction(() => Settings.RecycleReviewItems));
        actions.Register(new EmptyRecycleBinAction());
        actions.Register(new SteamUninstallAction());
        actions.Register(new HibernationOffAction());
        actions.Register(new OpenSettingsAction());

        var scanners = new ScannerRegistry();
        scanners.Register(new HibernationScanner());
        scanners.Register(new RecycleBinScanner());
        scanners.Register(new SteamUnplayedScanner());
        scanners.Register(new InstallerDetectionScanner());
        scanners.Register(new BigDownloadsScanner());
        scanners.Register(new LeftoverFinderScanner());
        scanners.Register(new SteamShaderCacheScanner());

        var rulesDir = rulesDirOverride
                       ?? Path.Combine(AppContext.BaseDirectory, "rules");
        AllRules = RuleLoader.LoadDirectory(rulesDir, actions.Names, scanners.Names);

        var runner = new RuleRunner(scanners, actions);
        Scan = new ScanWorkspace(runner, AllRules, Settings);
        SizeExplorer = new SizeExplorerWorkspace();

        ShowScanCommand = new RelayCommand(_ => CurrentTab = ShellTab.Scan);
        ShowSizeExplorerCommand = new RelayCommand(_ => CurrentTab = ShellTab.SizeExplorer);
        ShowSettingsCommand = new RelayCommand(_ => CurrentTab = ShellTab.Settings);

        ScanDriveCommand = new RelayCommand(p =>
        {
            CurrentTab = ShellTab.Scan;
            if (Scan.ScanCommand.CanExecute(p)) Scan.ScanCommand.Execute(p);
        }, p => Scan.ScanCommand.CanExecute(p));
        Scan.ScanCommand.CanExecuteChanged += (_, _) => ScanDriveCommand.RaiseCanExecuteChanged();
    }
}
