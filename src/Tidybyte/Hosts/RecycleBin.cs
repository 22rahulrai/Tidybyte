using System.Runtime.InteropServices;

namespace Tidybyte.Hosts;

/// <summary>
/// The current user's Recycle Bin, through the Windows shell: measure it, empty it, and move
/// things into it. Strings are marshalled by hand so every struct stays blittable.
/// </summary>
public static class RecycleBin
{
    /// <summary>Bytes and item count across every local drive that has a bin.</summary>
    public static (long bytes, int count) Measure()
    {
        long bytes = 0, items = 0;
        foreach (var drive in DriveInfo.GetDrives())
        {
            if (!drive.IsReady || drive.DriveType is not (DriveType.Fixed or DriveType.Removable)) continue;
            var query = new Shell.BinQuery { Size = Marshal.SizeOf<Shell.BinQuery>() };
            if (Shell.SHQueryRecycleBinW(drive.RootDirectory.FullName, ref query) != 0) continue;
            bytes += query.TotalBytes;
            items += query.TotalItems;
        }
        return (bytes, (int)Math.Min(items, int.MaxValue));
    }

    /// <summary>Empties every bin. An already-empty bin counts as success.</summary>
    public static (bool ok, string? error) Empty()
    {
        var hr = Shell.SHEmptyRecycleBinW(IntPtr.Zero, null,
            Shell.EmptyNoConfirm | Shell.EmptyNoProgress | Shell.EmptyNoSound);
        return hr is 0 or Shell.EmptyAlreadyEmpty
            ? (true, null)
            : (false, $"Windows could not empty the Recycle Bin (0x{hr:X8}).");
    }

    /// <summary>
    /// Moves one file or folder into the bin. When Windows can't keep it there (too large,
    /// no bin on that drive) it asks the user first instead of deleting quietly.
    /// </summary>
    public static bool Send(string path)
    {
        // The shell wants a list of names ended by an extra NUL.
        var names = Marshal.StringToHGlobalUni(path + '\0');
        try
        {
            var op = new Shell.FileOp
            {
                Function = Shell.OpDelete,
                From = names,
                Flags = Shell.KeepUndo | Shell.NoConfirm | Shell.Silent | Shell.NoErrorUi | Shell.WarnIfPermanent,
            };
            return Shell.SHFileOperationW(ref op) == 0 && op.AnyAborted == 0;
        }
        finally { Marshal.FreeHGlobal(names); }
    }

    private static class Shell
    {
        public const int EmptyAlreadyEmpty = unchecked((int)0x8000_0000);
        public const uint EmptyNoConfirm = 0x1;
        public const uint EmptyNoProgress = 0x2;
        public const uint EmptyNoSound = 0x4;

        public const uint OpDelete = 0x3;
        public const ushort Silent = 0x0004;
        public const ushort NoConfirm = 0x0010;
        public const ushort KeepUndo = 0x0040;          // = recycle instead of delete
        public const ushort NoErrorUi = 0x0400;
        public const ushort WarnIfPermanent = 0x4000;

        [StructLayout(LayoutKind.Sequential)]
        public struct BinQuery
        {
            public int Size;
            public long TotalBytes;
            public long TotalItems;
        }

        /// <summary>SHFILEOPSTRUCTW for 64-bit Windows (natural alignment).</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct FileOp
        {
            public IntPtr Owner;
            public uint Function;
            public IntPtr From;
            public IntPtr To;
            public ushort Flags;
            public int AnyAborted;
            public IntPtr NameMappings;
            public IntPtr ProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHQueryRecycleBinW(string rootPath, ref BinQuery info);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHEmptyRecycleBinW(IntPtr owner, string? rootPath, uint flags);

        [DllImport("shell32.dll")]
        public static extern int SHFileOperationW(ref FileOp operation);
    }
}
