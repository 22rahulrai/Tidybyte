using System.Collections.Concurrent;
using System.IO.Enumeration;
using System.Runtime.ExceptionServices;

namespace Tidybyte.Engine.Space;

/// <summary>A folder in the drive map. Sizes include everything below it.</summary>
public sealed class MapNode
{
    public required string Name { get; init; }
    public required string FullPath { get; init; }
    public MapNode? Parent { get; init; }
    public long Size { get; internal set; }
    /// <summary>Bytes of files sitting directly in this folder (not in subfolders).</summary>
    public long FileBytes { get; internal set; }
    public int FileCount { get; internal set; }
    public List<MapNode> Children { get; internal set; } = new();
    /// <summary>Largest files directly in this folder (kept for the drive root only).</summary>
    public List<MapFile> TopFiles { get; internal set; } = new();

    /// <summary>Subfolders still being read; the folder is finished when this reaches zero.</summary>
    internal int Unfinished;
}

public sealed record MapFile(string FullPath, long Size)
{
    public string Name => Path.GetFileName(FullPath);
}

/// <summary>
/// Reads a whole drive once, read-only, into a folder-size tree.
/// <para>
/// Folders go on one shared to-do stack that several workers drain together, so a deep
/// folder on one side of the drive never leaves the other workers idle. Each folder counts
/// its unfinished subfolders; when the last one reports in, the folder totals itself and
/// reports to its own parent, so sizes roll up from the leaves without a second pass.
/// </para>
/// Links (junctions, symlinks, mount points) are never entered, so nothing is counted twice.
/// <see cref="FilesSeen"/> and <see cref="BytesSeen"/> may be read while the walk runs.
/// </summary>
public sealed class DriveMapper
{
    private const int LargestKept = 40;
    private const int RootFilesKept = 5;
    private const long LargestMinBytes = 20L * 1024 * 1024;

    private long _filesSeen, _bytesSeen;
    private readonly LargestFiles _largest = new(LargestKept, LargestMinBytes);

    public long FilesSeen => Interlocked.Read(ref _filesSeen);
    public long BytesSeen => Interlocked.Read(ref _bytesSeen);

    /// <summary>The largest files found so far, biggest first.</summary>
    public IReadOnlyList<MapFile> BiggestFiles => _largest.Snapshot();

    private static readonly EnumerationOptions SingleLevel = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        ReturnSpecialDirectories = false,
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    public MapNode Map(string root, CancellationToken ct = default)
    {
        var top = new MapNode { Name = root.TrimEnd('\\'), FullPath = root };
        var todo = new ConcurrentStack<MapNode>();
        todo.Push(top);
        var open = 1; // folders pushed but not yet read
        using var wake = new SemaphoreSlim(0);
        var workerCount = Math.Clamp(Environment.ProcessorCount, 2, 8);

        void Worker()
        {
            while (Volatile.Read(ref open) > 0 && !ct.IsCancellationRequested)
            {
                if (!todo.TryPop(out var folder))
                {
                    wake.Wait(15);
                    continue;
                }

                var subfolders = Read(folder, isRoot: ReferenceEquals(folder, top));
                if (subfolders.Length == 0)
                {
                    Finish(folder);
                }
                else
                {
                    Interlocked.Add(ref open, subfolders.Length);
                    todo.PushRange(subfolders);
                    wake.Release(Math.Min(subfolders.Length, workerCount));
                }

                if (Interlocked.Decrement(ref open) == 0) wake.Release(workerCount);
            }
        }

        try
        {
            Parallel.Invoke(Enumerable.Repeat<Action>(Worker, workerCount).ToArray());
        }
        catch (AggregateException ae) when (ae.InnerExceptions.Count > 0)
        {
            ExceptionDispatchInfo.Capture(ae.InnerExceptions[0]).Throw();
        }

        ct.ThrowIfCancellationRequested();
        return top;
    }

    /// <summary>Reads one folder level: tallies its own files, returns its subfolders.</summary>
    private MapNode[] Read(MapNode folder, bool isRoot)
    {
        var subfolders = new List<MapNode>();
        var rootFiles = isRoot ? new PriorityQueue<MapFile, long>() : null;
        long bytes = 0;
        var count = 0;

        try
        {
            var entries = new FileSystemEnumerable<(string Name, bool IsFolder, long Length)>(
                folder.FullPath,
                (ref FileSystemEntry e) => (e.FileName.ToString(), e.IsDirectory, e.IsDirectory ? 0L : e.Length),
                SingleLevel);

            foreach (var entry in entries)
            {
                var path = Path.Combine(folder.FullPath, entry.Name);
                if (entry.IsFolder)
                {
                    subfolders.Add(new MapNode { Name = entry.Name, FullPath = path, Parent = folder });
                    continue;
                }

                bytes += entry.Length;
                count++;
                _largest.Offer(path, entry.Length);
                if (rootFiles is not null)
                {
                    rootFiles.Enqueue(new MapFile(path, entry.Length), entry.Length);
                    if (rootFiles.Count > RootFilesKept) rootFiles.Dequeue(); // drop the smallest
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException
                                   or System.Security.SecurityException) { }

        folder.FileBytes = bytes;
        folder.FileCount = count;
        if (rootFiles is not null)
            folder.TopFiles = rootFiles.UnorderedItems.Select(x => x.Element)
                .OrderByDescending(f => f.Size).ToList();
        folder.Children = subfolders;
        folder.Unfinished = subfolders.Count;

        Interlocked.Add(ref _filesSeen, count);
        Interlocked.Add(ref _bytesSeen, bytes);
        return subfolders.ToArray();
    }

    /// <summary>Totals a folder whose subfolders are all done, then reports to its parent.</summary>
    private static void Finish(MapNode folder)
    {
        for (var f = folder; f is not null; f = f.Parent)
        {
            long total = f.FileBytes;
            foreach (var c in f.Children) total += c.Size;
            f.Size = total;
            if (f.Children.Count > 1)
                f.Children = f.Children.OrderByDescending(c => c.Size).ToList();

            // Only the last subfolder to finish carries on upward.
            if (f.Parent is null || Interlocked.Decrement(ref f.Parent.Unfinished) != 0) return;
        }
    }

    /// <summary>A fixed-size min-heap: keeps the N largest files offered from any thread.</summary>
    private sealed class LargestFiles
    {
        private readonly int _capacity;
        private readonly PriorityQueue<MapFile, long> _heap = new();
        private readonly object _lock = new();
        private long _entryBar;

        public LargestFiles(int capacity, long minBytes)
        {
            _capacity = capacity;
            _entryBar = minBytes;
        }

        public void Offer(string path, long size)
        {
            if (size < Volatile.Read(ref _entryBar)) return; // cheap reject without the lock
            lock (_lock)
            {
                _heap.Enqueue(new MapFile(path, size), size);
                if (_heap.Count <= _capacity) return;
                _heap.Dequeue();
                Volatile.Write(ref _entryBar, Math.Max(_entryBar, _heap.Peek().Size));
            }
        }

        public IReadOnlyList<MapFile> Snapshot()
        {
            lock (_lock)
                return _heap.UnorderedItems.Select(x => x.Element).OrderByDescending(f => f.Size).ToList();
        }
    }
}
