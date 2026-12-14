using System.Text.RegularExpressions;
using Microsoft.Win32;
using Tidybyte.Engine.Fs;
using Tidybyte.Engine.Model;
using Tidybyte.Engine.Rules;
using Tidybyte.Platform;

namespace Tidybyte.Engine.Scanners;

/// <summary>
/// Suggests AppData folders that probably belong to apps that are gone. It leans hard toward
/// "leave it": a folder is only suggested when nothing installed claims it, it is not on the
/// rule's <c>skipNames</c> list, it has been quiet for <c>minAgeDays</c>, and it is big
/// enough to be worth a look. The rule is "Your call", so nothing here is ticked by default.
/// </summary>
public sealed class LeftoverFinderScanner : IScanner
{
    public string Name => "leftover-finder";

    private const long MinBytes = 50L * 1024 * 1024;
    private const int DefaultQuietDays = 90;

    public Task<Finding> ScanAsync(Rule rule, ScanContext ctx,
        IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var keep = new HashSet<string>(rule.Filters?.SkipNames ?? Array.Empty<string>(),
            StringComparer.OrdinalIgnoreCase);
        var quietSince = ctx.NowUtc.AddDays(-(rule.Filters?.MinAgeDays ?? DefaultQuietDays));
        var installed = InstalledIndex.Build();

        var items = new List<FindingItem>();
        foreach (var root in new[] { Env.LocalAppData, Env.AppData })
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
            foreach (var dir in Enumerate.SafeEnumerateDirs(root))
            {
                ct.ThrowIfCancellationRequested();
                var name = Path.GetFileName(dir);
                if (keep.Contains(name) || LooksSystemMade(dir, name) || installed.Claims(name)) continue;

                var m = Sizing.MeasureFolder(dir, ct);
                if (m.Bytes < MinBytes) continue;
                if (m.MaxLastWrite == DateTime.MinValue || m.MaxLastWrite > quietSince) continue;

                SafePath.AllowScannerException(Name, dir);
                items.Add(new FindingItem(dir, m.Bytes, m.MaxLastWrite, true));
            }
        }

        return Task.FromResult(new Finding(rule.Id, null, items, items.Sum(i => i.Size), items.Count));
    }

    /// <summary>Dot-folders, GUID-named folders and hidden/system folders are never apps' leftovers we can judge.</summary>
    private static bool LooksSystemMade(string dir, string name)
    {
        if (name.Length == 0 || name[0] == '.') return true;
        if (Guid.TryParse(name.Trim('{', '}'), out _)) return true;
        try { return (File.GetAttributes(dir) & (FileAttributes.Hidden | FileAttributes.System)) != 0; }
        catch { return true; }
    }

    /// <summary>
    /// Everything Windows can tell us is installed, boiled down to lowercase letters and digits
    /// so "Foo Bar, Inc." and "FooBar" meet. A folder is claimed when its whole name matches,
    /// one of its words matches, or one name is the start of the other.
    /// </summary>
    private sealed class InstalledIndex
    {
        private static readonly HashSet<string> NoiseWords = new(StringComparer.Ordinal)
        {
            "corporation", "software", "systems", "technologies", "limited", "company", "group",
            "update", "version", "edition", "runtime", "redistributable", "setup", "installer",
        };

        private static readonly Regex WordSplit = new(@"[^A-Za-z0-9]+|(?<=[a-z])(?=[A-Z])", RegexOptions.Compiled);

        private readonly HashSet<string> _names = new(StringComparer.Ordinal);
        private readonly HashSet<string> _words = new(StringComparer.Ordinal);

        private static string Squash(string s) =>
            string.Concat(s.Where(char.IsLetterOrDigit)).ToLowerInvariant();

        private static IEnumerable<string> Words(string s) =>
            WordSplit.Split(s).Select(w => w.ToLowerInvariant()).Where(w => w.Length >= 4 && !NoiseWords.Contains(w));

        private void Add(string? label)
        {
            if (string.IsNullOrWhiteSpace(label)) return;
            var whole = Squash(label);
            if (whole.Length >= 3) _names.Add(whole);
            foreach (var w in Words(label)) _words.Add(w);
        }

        public bool Claims(string folderName)
        {
            var key = Squash(folderName);
            if (key.Length < 4) return true; // too short to tell apart: never suggest it
            if (_names.Contains(key)) return true;
            if (Words(folderName).Any(_words.Contains)) return true;
            foreach (var n in _names)
                if (n.Length >= 5 && (key.StartsWith(n, StringComparison.Ordinal) || n.StartsWith(key, StringComparison.Ordinal)))
                    return true;
            return false;
        }

        public static InstalledIndex Build()
        {
            var index = new InstalledIndex();
            foreach (var label in Labels()) index.Add(label);
            return index;
        }

        private static IEnumerable<string?> Labels()
        {
            foreach (var label in UninstallEntries()) yield return label;

            // Apps copied straight into a program folder often have no uninstall entry.
            var programDirs = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Path.Combine(Env.LocalAppData, "Programs"),
            };
            foreach (var pd in programDirs)
                foreach (var d in Enumerate.SafeEnumerateDirs(pd))
                    yield return Path.GetFileName(d);

            // Store apps: "Publisher.AppName_8wekyb3d8bbwe" → both halves count.
            foreach (var d in Enumerate.SafeEnumerateDirs(Path.Combine(Env.LocalAppData, "Packages")))
            {
                var family = Path.GetFileName(d).Split('_')[0];
                yield return family;
                foreach (var part in family.Split('.')) yield return part;
            }
        }

        private static List<string?> UninstallEntries()
        {
            const string key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
            var found = new List<string?>();
            void Read(RegistryHive hive, RegistryView view)
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using var list = baseKey.OpenSubKey(key);
                    if (list is null) return;
                    foreach (var sub in list.GetSubKeyNames())
                    {
                        using var app = list.OpenSubKey(sub);
                        found.Add(sub);
                        if (app is null) continue;
                        found.Add(app.GetValue("DisplayName") as string);
                        found.Add(app.GetValue("Publisher") as string);
                        if (app.GetValue("InstallLocation") is string where && where.Trim('\\', ' ').Length > 3)
                            found.Add(Path.GetFileName(where.TrimEnd('\\', ' ')));
                    }
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException
                                           or System.Security.SecurityException) { }
            }
            Read(RegistryHive.LocalMachine, RegistryView.Registry64);
            Read(RegistryHive.LocalMachine, RegistryView.Registry32);
            Read(RegistryHive.CurrentUser, RegistryView.Registry64);
            return found;
        }
    }
}
