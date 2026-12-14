using System.Collections.ObjectModel;
using System.Windows;
using Tidybyte.Engine.Fs;
using Tidybyte.Engine.Model;
using Tidybyte.Engine.Rules;
using Tidybyte.Platform;
using Tidybyte.Settings;

namespace Tidybyte.App;

public sealed class ScanWorkspace : Observable
{
    private readonly RuleRunner _runner;
    private readonly IReadOnlyList<Rule> _rules;
    private readonly UserSettings _settings;

    public ObservableCollection<DriveCard> Drives { get; } = new();
    public ObservableCollection<CategoryCard> Categories { get; } = new();
    public ObservableCollection<StepRow> Steps { get; } = new();

    private bool _scanning;
    /// <summary>True only while a scan runs: drives the full-screen scan view.</summary>
    public bool Scanning
    {
        get => _scanning;
        set { if (Set(ref _scanning, value)) BusyChanged(); }
    }

    private bool _cleaning;
    public bool Cleaning
    {
        get => _cleaning;
        set { if (Set(ref _cleaning, value)) BusyChanged(); }
    }

    public bool Busy => Scanning || Cleaning;

    private void BusyChanged()
    {
        Raise(nameof(Busy));
        Raise(nameof(ShowEmptyState));
        Raise(nameof(ShowResults));
        ScanCommand.RaiseCanExecuteChanged();
        ScanAllCommand.RaiseCanExecuteChanged();
        CleanCommand.RaiseCanExecuteChanged();
        CancelScanCommand.RaiseCanExecuteChanged();
        RunButtonCommand?.RaiseCanExecuteChanged();
    }

    private string _status = "Ready";
    public string Status { get => _status; set => Set(ref _status, value); }

    private int _progressDone;
    public int ProgressDone
    {
        get => _progressDone;
        set { if (Set(ref _progressDone, value)) { Raise(nameof(ProgressFraction)); Raise(nameof(ProgressText)); } }
    }

    private int _progressTotal;
    public int ProgressTotal
    {
        get => _progressTotal;
        set { if (Set(ref _progressTotal, value)) { Raise(nameof(ProgressFraction)); Raise(nameof(ProgressText)); } }
    }

    public double ProgressFraction =>
        ProgressTotal == 0 ? 0 : (double)ProgressDone / ProgressTotal;

    public string ProgressText => $"{ProgressDone} of {ProgressTotal} places checked";

    private long _runningBytes;
    public long RunningBytes
    {
        get => _runningBytes;
        set { if (Set(ref _runningBytes, value)) Raise(nameof(RunningBytesText)); }
    }
    public string RunningBytesText => Sizing.Humanize(RunningBytes);

    private string? _runningRule;
    public string? RunningRule { get => _runningRule; set => Set(ref _runningRule, value); }

    private string _currentTitle = "";
    public string CurrentTitle { get => _currentTitle; set => Set(ref _currentTitle, value); }

    private string _currentDescription = "";
    public string CurrentDescription { get => _currentDescription; set => Set(ref _currentDescription, value); }

    private string _scanTargetText = "";
    public string ScanTargetText { get => _scanTargetText; set => Set(ref _scanTargetText, value); }

    public string SelectedText =>
        Sizing.Humanize(Categories.Sum(c => c.TotalSelectedBytes));

    public bool HasResults => Categories.Any(c => c.Rows.Any(r => r.ItemCount > 0));

    public long SafeFoundBytes => Categories
        .SelectMany(c => c.Rows)
        .Where(r => !r.IsReview)
        .Sum(r => r.TotalBytes);

    public long ReviewFoundBytes => Categories
        .SelectMany(c => c.Rows)
        .Where(r => r.IsReview)
        .Sum(r => r.TotalBytes);

    public string SafeFoundText => Sizing.Humanize(SafeFoundBytes);
    public string ReviewFoundText => Sizing.Humanize(ReviewFoundBytes);

    public string HeroHeadline => SafeFoundText;

    /// <summary>What the headline number is made of, biggest first, plus any "your call" extra.</summary>
    public string HeroSubline
    {
        get
        {
            var top = Categories.SelectMany(c => c.Rows)
                .Where(r => !r.IsReview && r.TotalBytes > 0)
                .OrderByDescending(r => r.TotalBytes)
                .Take(3)
                .Select(r => r.Title.ToLowerInvariant())
                .ToList();
            var parts = new List<string>();
            if (top.Count > 0)
                parts.Add("Mostly " + (top.Count == 1 ? top[0]
                    : string.Join(", ", top.Take(top.Count - 1)) + " and " + top[^1]) + ".");
            if (ReviewFoundBytes > 0)
                parts.Add($"Another {ReviewFoundText} is your call, so it isn't selected.");
            return string.Join(" ", parts);
        }
    }

    private bool _scannedOnce;
    // The scan screen covers these while scanning, so they stay put underneath:
    // that lets the scan screen crossfade over them instead of cutting to blank.
    public bool ShowResults => HasResults;
    public bool ShowEmptyState => !HasResults;
    public string EmptyTitle => _scannedOnce ? "Nothing worth cleaning right now" : "See what's taking up space";
    public string EmptyBody => _scannedOnce
        ? "Your caches and temp folders are already small. Check again in a few weeks."
        : "Tidybyte checks caches, temp files, old installers and app leftovers. Nothing is deleted until you choose.";
    public string ScanButtonText => _scannedOnce ? "Scan again" : "Scan all drives";

    public string CleanButtonText => $"Clean up {SelectedText}";

    public bool IsElevated { get; } = Env.IsElevated();
    public bool ShowAdminBanner => !IsElevated && _rules.Any(r => r.RequiresAdmin);

    public RelayCommand RestartAsAdminCommand { get; } = new(_ => RestartElevated());

    public RelayCommand ScanCommand { get; }
    public RelayCommand ScanAllCommand { get; }
    public RelayCommand CleanCommand { get; }
    public RelayCommand CancelScanCommand { get; }
    /// <summary>A row's own button (Turn off hibernation, Open Storage settings).</summary>
    public RelayCommand RunButtonCommand { get; }

    private CancellationTokenSource? _cts;
    private static readonly TimeSpan MinScanScreen = TimeSpan.FromMilliseconds(1800);

    public ScanWorkspace(RuleRunner runner, IReadOnlyList<Rule> rules, UserSettings settings)
    {
        _runner = runner;
        _rules = rules;
        _settings = settings;

        foreach (var d in Tidybyte.Platform.Drives.FixedAndRemovable(includeRemovable: true))
        {
            if (d.IsRemovable && !settings.RemovableDrivesEnabled.Contains(d.Letter)) continue;
            Drives.Add(new DriveCard(d));
        }

        ScanCommand = new RelayCommand(
            p => _ = SafeInvoke(() => RunScan(p as DriveCard)),
            _ => !Busy);
        ScanAllCommand = new RelayCommand(
            _ => _ = SafeInvoke(() => RunScan(null)),
            _ => !Busy);
        CleanCommand = new RelayCommand(
            _ => _ = SafeInvoke(RunClean),
            _ => !Busy && Categories.Any(c => c.Rows.Any(r => r.Selected)));
        CancelScanCommand = new RelayCommand(
            _ => _cts?.Cancel(),
            _ => Scanning);
        RunButtonCommand = new RelayCommand(
            p => { if (p is FindingRow row) _ = SafeInvoke(() => RunButton(row)); },
            _ => !Busy);
    }

    private static void RestartElevated()
    {
        Native.RelaunchElevated();
        Application.Current?.Shutdown();
    }

    private async Task SafeInvoke(Func<Task> work)
    {
        try { await work(); }
        catch (OperationCanceledException) { Status = "Cancelled"; }
        catch (Exception ex) { Status = "Error: " + ex.Message; }
        finally
        {
            Scanning = false;
            Cleaning = false;
        }
    }

    private async Task RunScan(DriveCard? targetDrive)
    {
        if (Busy) return;
        Scanning = true;
        ScanTargetText = targetDrive is null ? "Scanning all drives" : $"Scanning drive {targetDrive.Letter}";
        foreach (var d in Drives)
        {
            d.IsActive = targetDrive is null || ReferenceEquals(d, targetDrive);
            d.ReclaimBytes = 0;
        }
        Status = targetDrive is null ? "Scanning all drives..." : $"Scanning {targetDrive.Letter}...";
        ProgressDone = 0;
        RunningBytes = 0;
        RunningRule = null;
        CurrentTitle = "Getting ready";
        CurrentDescription = "";
        RaiseHeroChanged();

        var enabledRules = _rules
            .Where(r => _settings.IsRuleEnabled(r.Id, r.EnabledByDefault))
            .ToList();
        ProgressTotal = enabledRules.Count;

        Steps.Clear();
        foreach (var r in enabledRules)
        {
            var sr = new StepRow(r);
            if (r.RequiresAdmin && !IsElevated) sr.State = StepState.Skipped;
            Steps.Add(sr);
        }

        _cts = new CancellationTokenSource();
        var ctx = new ScanContext(
            Platform.Drives.FixedAndRemovable(includeRemovable: true),
            targetDrive?.Letter,
            DateTime.UtcNow);

        var inFlight = new Dictionary<string, long>(StringComparer.Ordinal);
        long finishedBytes = 0;
        var progress = new Progress<ScanProgress>(sp =>
        {
            if (!Scanning) return; // late report after the scan finished
            if (sp.Phase == ScanPhase.Running)
            {
                inFlight[sp.RuleId] = sp.RuleBytes;
                RunningBytes = finishedBytes + inFlight.Values.Sum();
                return;
            }
            if (sp.Phase == ScanPhase.Finished)
            {
                inFlight.Remove(sp.RuleId);
                finishedBytes = Math.Max(finishedBytes, sp.BytesSoFar);
            }
            ProgressDone = sp.RulesDone;
            RunningBytes = finishedBytes + inFlight.Values.Sum();
            RunningRule = sp.RuleId;
            var step = Steps.FirstOrDefault(s => s.RuleId == sp.RuleId);
            if (step is not null)
            {
                if (sp.Phase == ScanPhase.Started)
                {
                    CurrentTitle = step.Title;
                    CurrentDescription = step.Description ?? "";
                    if (step.State != StepState.Skipped) step.State = StepState.Scanning;
                }
                else if (step.State != StepState.Skipped)
                {
                    step.Bytes = sp.RuleBytes;
                    step.State = StepState.Done;
                    var max = Steps.Max(s => s.Bytes);
                    foreach (var s in Steps) s.Share = max > 0 ? (double)s.Bytes / max : 0;
                    // Point "now checking" at something still running, not at what just finished.
                    if (Steps.FirstOrDefault(s => s.IsScanning) is { } still)
                    {
                        CurrentTitle = still.Title;
                        CurrentDescription = still.Description ?? "";
                    }
                }
            }
            Status = $"Scanned {sp.RulesDone}/{sp.RulesTotal} — {sp.RuleId}";
        });

        Report report;
        List<CategoryCard> cards;
        var started = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            report = await _runner.ScanAsync(enabledRules, ctx, progress, _cts.Token);
            // Grouping 20k+ items and reading the process list is real work: keep it off the UI thread.
            var built = Task.Run(() => BuildCards(report, enabledRules), _cts.Token);
            // A fast PC finishes in a blink; keep the scan view up long enough to read it.
            var rest = MinScanScreen - started.Elapsed;
            if (rest > TimeSpan.Zero) await Task.Delay(rest, _cts.Token);
            cards = await built;
        }
        catch (OperationCanceledException)
        {
            Status = "Scan stopped";
            Scanning = false;
            RaiseHeroChanged();
            return;
        }

        _scannedOnce = true;
        AttachCards(cards);      // results first, then leave the scan view: no empty-state flash
        Scanning = false;
        UpdateDriveReclaim();
        _settings.LastScan = DateTimeOffset.Now;
        try { _settings.Save(); } catch { }

        Status = report.Errors.Count == 0
            ? $"Checked {enabledRules.Count} places. Found {Sizing.Humanize(report.TotalBytes)}."
            : $"Checked {enabledRules.Count} places. Found {Sizing.Humanize(report.TotalBytes)}. {report.Errors.Count} couldn't be read.";
        RaiseHeroChanged();
    }

    private void RaiseHeroChanged()
    {
        Raise(nameof(SelectedText));
        Raise(nameof(HasResults));
        Raise(nameof(SafeFoundBytes));
        Raise(nameof(ReviewFoundBytes));
        Raise(nameof(SafeFoundText));
        Raise(nameof(ReviewFoundText));
        Raise(nameof(HeroHeadline));
        Raise(nameof(HeroSubline));
        Raise(nameof(CleanButtonText));
        Raise(nameof(ShowResults));
        Raise(nameof(ShowEmptyState));
        Raise(nameof(EmptyTitle));
        Raise(nameof(EmptyBody));
        Raise(nameof(ScanButtonText));
        CleanCommand.RaiseCanExecuteChanged();
    }

    /// <summary>Spreads what's still listed over the sidebar drive gauges.</summary>
    private void UpdateDriveReclaim()
    {
        var system = Env.SystemDrive.TrimEnd(Path.DirectorySeparatorChar);
        var perDrive = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Categories.SelectMany(c => c.Rows))
            foreach (var it in row.Finding.Items)
            {
                var root = Path.IsPathFullyQualified(it.Path) ? Path.GetPathRoot(it.Path)?.TrimEnd(Path.DirectorySeparatorChar) : null;
                var key = root ?? row.Finding.DriveLetter?.TrimEnd(Path.DirectorySeparatorChar) ?? system;
                perDrive[key] = perDrive.GetValueOrDefault(key) + it.Size;
            }
        foreach (var d in Drives)
            d.ReclaimBytes = perDrive.GetValueOrDefault(d.Letter.TrimEnd(Path.DirectorySeparatorChar));
    }

    /// <summary>Builds the result cards. Pure model work, safe on a background thread.</summary>
    private static List<CategoryCard> BuildCards(Report report, IReadOnlyList<Rule> enabledRules)
    {
        var running = Native.RunningProcessNames();
        var byCat = new Dictionary<string, CategoryCard>(StringComparer.Ordinal);
        var ruleMap = enabledRules.ToDictionary(r => r.Id);
        foreach (var f in report.Findings)
        {
            if (!ruleMap.TryGetValue(f.RuleId, out var r)) continue;
            if (!byCat.TryGetValue(r.Category, out var card))
            {
                card = new CategoryCard(r.Category);
                byCat[r.Category] = card;
            }
            card.Rows.Add(new FindingRow(r, f, running));
        }
        var result = new List<CategoryCard>();
        foreach (var c in byCat.Values.OrderBy(c => CategoryOrder(c.Name)))
        {
            var ordered = c.Rows.OrderByDescending(r => r.TotalBytes).ToList();
            c.Rows.Clear();
            foreach (var r in ordered) c.Rows.Add(r);
            result.Add(c);
        }
        return result;
    }

    /// <summary>UI thread: wire selection tracking and show the cards.</summary>
    private void AttachCards(List<CategoryCard> cards)
    {
        Categories.Clear(); // the previous results stayed visible under the scan screen until now
        foreach (var c in cards)
        {
            foreach (var row in c.Rows)
            {
                row.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName is nameof(FindingRow.Selected) or nameof(FindingRow.SelectedBytes))
                    {
                        Raise(nameof(SelectedText));
                        Raise(nameof(CleanButtonText));
                        CleanCommand.RaiseCanExecuteChanged();
                    }
                };
            }
            c.RefreshDerived();
            Categories.Add(c);
        }
    }

    private static int CategoryOrder(string name) => name switch
    {
        "system" => 0, "browser" => 1, "apps" => 2, "games" => 3, "leftover" => 4, _ => 99
    };

    private async Task RunClean()
    {
        if (Busy) return;
        var work = new List<(Rule, IReadOnlyList<FindingItem>)>();
        var rowsByRule = new Dictionary<string, FindingRow>(StringComparer.Ordinal);
        foreach (var c in Categories)
            foreach (var row in c.Rows.Where(r => r.Selected && r.ItemCount > 0))
            {
                var items = row.SelectedItems;
                if (items.Count == 0) continue;
                work.Add((row.Rule, items));
                rowsByRule[row.Rule.Id] = row;
            }

        if (work.Count == 0) return;
        Cleaning = true;

        _cts = new CancellationTokenSource();
        var progress = new Progress<CleanProgress>(cp =>
        {
            if (!Cleaning) return;
            Status = $"Cleaning {cp.RuleId}... {Sizing.Humanize(cp.BytesSoFar)}";
        });

        IReadOnlyList<CleanOutcome> outcomes;
        try { outcomes = await _runner.CleanAsync(work, progress, _cts.Token); }
        catch (OperationCanceledException) { Status = "Clean cancelled"; Cleaning = false; return; }

        long freed = outcomes.Sum(o => o.BytesFreed);
        long recycled = outcomes.Sum(o => o.BytesRecycled);
        long handed = outcomes.Sum(o => o.BytesHandedOff);
        int partialCount = outcomes.Sum(o => o.PartiallyCleaned.Count);
        int skippedCount = outcomes.Sum(o => o.Skipped.Count);
        var elevateNeeded = outcomes.Any(o => o.NeedsElevation);
        var failed = outcomes.Where(o => o.FailureMessage is not null && !o.NeedsElevation).ToList();

        var parts = new List<string> { $"Freed {Sizing.Humanize(freed)}." };
        if (recycled > 0) parts.Add($"{Sizing.Humanize(recycled)} moved to the Recycle Bin.");
        if (handed > 0) parts.Add($"{Sizing.Humanize(handed)} handed to Steam to uninstall.");
        if (skippedCount > 0) parts.Add($"{skippedCount} files in use or protected were skipped.");
        if (partialCount > 0) parts.Add($"{partialCount} folders only partly cleaned.");
        if (failed.Count > 0) parts.Add($"{failed.Count} rules failed.");
        if (elevateNeeded) parts.Add("Some items need admin.");
        Status = string.Join(" ", parts);

        DropFinishedRows(outcomes, rowsByRule);
        UpdateDriveReclaim();
        Cleaning = false;
        RaiseHeroChanged();

        if (elevateNeeded && !IsElevated)
        {
            var answer = MessageBox.Show(
                "Some items can only be cleaned as Administrator.\n\nRestart Tidybyte as admin now? You'll need to scan again.",
                "Tidybyte", MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (answer == MessageBoxResult.Yes) RestartElevated();
        }
    }

    private async Task RunButton(FindingRow row)
    {
        if (Busy || row.Rule.Button is null) return;

        if (row.Rule.Action == "hibernation-off")
        {
            var answer = MessageBox.Show(
                $"Turn off hibernation?\n\nWindows deletes the hibernation file and frees {row.SizeText}. " +
                "Hibernate and Fast Startup stop working until you turn it back on (powercfg /h on).",
                "Tidybyte", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes) return;
        }

        Cleaning = true;
        Status = row.Rule.Action == "hibernation-off" ? "Turning off hibernation…" : $"{row.ButtonLabel}…";
        _cts = new CancellationTokenSource();
        IReadOnlyList<CleanOutcome> outcomes;
        try
        {
            outcomes = await _runner.CleanAsync(new[] { (row.Rule, (IReadOnlyList<FindingItem>)row.Finding.Items) },
                null, _cts.Token);
        }
        finally { Cleaning = false; }

        var o = outcomes[0];
        if (o.FailureMessage is not null)
        {
            Status = o.FailureMessage;
            return;
        }
        if (o.BytesFreed > 0)
        {
            Status = $"Done. Freed {Sizing.Humanize(o.BytesFreed)}.";
            foreach (var c in Categories)
                if (c.Rows.Remove(row)) { c.RefreshDerived(); break; }
            foreach (var empty in Categories.Where(c => !c.HasAnyVisible).ToList())
                Categories.Remove(empty);
            UpdateDriveReclaim();
            RaiseHeroChanged();
        }
        else
        {
            Status = "Opened Windows Settings. Scan again after removing it there.";
        }
    }

    /// <summary>
    /// Rows that were fully handled leave the list, so the totals stop showing space that's
    /// already gone. Anything skipped, partial, failed or needing admin stays visible.
    /// </summary>
    private void DropFinishedRows(IReadOnlyList<CleanOutcome> outcomes, Dictionary<string, FindingRow> rowsByRule)
    {
        foreach (var o in outcomes)
        {
            if (o.NeedsElevation || o.FailureMessage is not null) continue;
            if (o.Skipped.Count > 0 || o.PartiallyCleaned.Count > 0) continue;
            if (!rowsByRule.TryGetValue(o.RuleId, out var row)) continue;
            if (row.SelectedItems.Count != row.ItemCount) continue; // only some subgroups were picked
            foreach (var c in Categories)
                if (c.Rows.Remove(row)) { c.RefreshDerived(); break; }
        }
        foreach (var empty in Categories.Where(c => !c.HasAnyVisible).ToList())
            Categories.Remove(empty);
    }
}
