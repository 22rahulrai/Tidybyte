using Tidybyte.Engine.Fs;
using Tidybyte.Engine.Model;
using Tidybyte.Engine.Rules;
using Tidybyte.Hosts;
using Tidybyte.Platform;
using Microsoft.Extensions.FileSystemGlobbing;

namespace Tidybyte.Engine.Actions;

/// <summary>
/// Deletes what a rule found. Every delete goes through <see cref="GuardedFs"/>: the path must
/// really live where it claims (no junction / symlink on the way) and the check and the delete
/// share one handle. A refused or locked item is skipped; the rest of the rule still runs.
/// "Your call" (review) rules can send items to the Recycle Bin instead.
/// </summary>
public sealed class DeleteFilesAction : IAction
{
    private readonly Func<bool> _recycleReview;

    public DeleteFilesAction(Func<bool>? recycleReview = null)
    {
        _recycleReview = recycleReview ?? (() => false);
    }

    public string Name => "delete-files";

    public Task<CleanOutcome> ExecuteAsync(Rule rule, IReadOnlyList<FindingItem> items,
        IProgress<CleanProgress>? progress, CancellationToken ct)
    {
        if (rule.RequiresAdmin && !Env.IsElevated())
            return Task.FromResult(CleanOutcome.Elevate(rule.Id, "admin required"));

        long freed = 0, recycled = 0;
        int removed = 0;
        var skipped = new List<SkippedItem>();
        var partial = new List<PartialClean>();
        var emptiedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var recycle = rule.Safety == Safety.Review && _recycleReview();

        foreach (var item in items)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report(new CleanProgress(rule.Id, item.Path, freed + recycled, removed));

            var allowed = rule.Scanner is { } s
                ? SafePath.IsAllowedForScanner(s, item.Path)
                : SafePath.IsAllowed(item.Path);
            if (!allowed)
            {
                if (Exists(item.Path)) skipped.Add(new SkippedItem(item.Path, "outside the folders Tidybyte may clean"));
                continue;
            }

            var real = GuardedFs.RealPath(item.Path);
            if (real is null)
            {
                if (Exists(item.Path)) skipped.Add(new SkippedItem(item.Path, "reached through a link; left alone"));
                continue; // vanished since the scan: nothing to do
            }
            if (GuardedFs.IsProtected(real))
            {
                skipped.Add(new SkippedItem(item.Path, "protected location"));
                continue;
            }

            if (recycle)
            {
                var size = item.IsDirectory ? Sizing.MeasureFolder(real, ct).Bytes : LengthOf(real);
                if (RecycleBin.Send(real) && !Exists(real))
                { recycled += size; removed++; }
                else skipped.Add(new SkippedItem(item.Path, "could not move to Recycle Bin"));
                continue;
            }

            if (item.IsDirectory)
            {
                var (dirFreed, dirRemoved, dirFailed) = DeleteDir(real, ct);
                freed += dirFreed; removed += dirRemoved;
                if (dirFailed > 0)
                    partial.Add(new PartialClean(item.Path, dirFailed, Math.Max(0, item.Size - dirFreed)));
                else
                    GuardedFs.TryDelete(real, real); // the folder itself, now empty
            }
            else
            {
                var len = LengthOf(real);
                if (GuardedFs.TryDelete(real, real))
                {
                    freed += len; removed++;
                    if (Path.GetDirectoryName(real) is { } dir) emptiedDirs.Add(dir);
                }
                else skipped.Add(new SkippedItem(item.Path, "in use or access denied"));
            }
        }

        if (emptiedDirs.Count > 0) PruneEmptyDirs(rule, emptiedDirs);

        return Task.FromResult(new CleanOutcome(
            rule.Id, freed, removed, skipped, partial, false, null, BytesRecycled: recycled));
    }

    private static bool Exists(string p) => File.Exists(p) || Directory.Exists(p);

    private static long LengthOf(string file)
    {
        try { return new FileInfo(file).Length; }
        catch { return 0; }
    }

    /// <summary>Empties a folder through handle-checked deletes. Locked files are counted, not forced.</summary>
    private static (long freed, int removed, int failed) DeleteDir(string root, CancellationToken ct)
    {
        long freed = 0; int removed = 0, failed = 0;
        var files = Enumerate.SafeEnumerateFiles(root, "*", Enumerate.Recursive()).ToList();
        foreach (var f in files)
        {
            ct.ThrowIfCancellationRequested();
            var len = LengthOf(f);
            if (GuardedFs.TryDelete(f, root)) { freed += len; removed++; }
            else if (File.Exists(f)) failed++;
        }
        var dirs = Enumerate.SafeEnumerateDirs(root, "*", Enumerate.Recursive()).ToList();
        foreach (var d in dirs.OrderByDescending(Depth))
            GuardedFs.TryDelete(d, root); // only succeeds when empty
        return (freed, removed, failed);
    }

    private static int Depth(string p) => p.Count(c => c == '\\');

    /// <summary>
    /// After deleting files matched by a glob such as <c>Chrome/User Data/Default/Cache/**/*</c>,
    /// removes subfolders left empty. The anchor folder (<c>.../Cache</c>, the part before the
    /// last <c>**</c>) and everything above it are always kept.
    /// </summary>
    private static void PruneEmptyDirs(Rule rule, HashSet<string> emptiedDirs)
    {
        if (rule.Paths is not { Count: > 0 }) return;
        var drives = Drives.FixedAndRemovable(includeRemovable: true);

        var anchors = new List<(string Base, Matcher Full, Matcher? Keep)>();
        foreach (var spec in rule.Paths)
        {
            var full = new Matcher(StringComparison.OrdinalIgnoreCase);
            full.AddInclude(spec.Glob);
            var keepGlob = KeepGlob(spec.Glob);
            Matcher? keep = null;
            if (keepGlob.Length > 0)
            {
                keep = new Matcher(StringComparison.OrdinalIgnoreCase);
                keep.AddInclude(keepGlob);
            }
            foreach (var r in Match.Resolve(spec, drives))
                if (GuardedFs.RealPath(r.Base) is { } trusted)
                    anchors.Add((trusted, full, keep));
        }

        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in emptiedDirs)
        {
            foreach (var (baseDir, full, keep) in anchors)
            {
                if (!GuardedFs.IsWithin(dir, baseDir) || dir.Length <= baseDir.Length) continue;
                var probe = Path.GetRelativePath(baseDir, Path.Combine(dir, "x")).Replace('\\', '/');
                // The file pattern ends in "*", so any name under a matching folder matches.
                if (!full.Match(probe).HasMatches) continue;

                var cur = dir;
                while (cur.Length > baseDir.Length && GuardedFs.IsWithin(cur, baseDir))
                {
                    var rel = Path.GetRelativePath(baseDir, cur).Replace('\\', '/');
                    if (keep is not null && keep.Match(rel).HasMatches) break;
                    if (GuardedFs.IsProtected(cur)) break;
                    candidates.Add(cur);
                    cur = Path.GetDirectoryName(cur) ?? baseDir;
                }
                if (candidates.Count > 0) { PruneFrom(candidates, baseDir); candidates.Clear(); }
                break;
            }
        }
    }

    private static void PruneFrom(HashSet<string> dirs, string root)
    {
        foreach (var d in dirs.OrderByDescending(Depth))
            GuardedFs.TryDelete(d, root); // fails harmlessly when not empty
    }

    /// <summary>Glob prefix naming the folder to keep: everything before the last "/**".</summary>
    internal static string KeepGlob(string glob)
    {
        var g = glob.Replace('\\', '/');
        var idx = g.LastIndexOf("/**", StringComparison.Ordinal);
        if (idx > 0) return g[..idx];
        if (g.StartsWith("**", StringComparison.Ordinal)) return "";
        var slash = g.LastIndexOf('/');
        return slash > 0 ? g[..slash] : "";
    }
}
