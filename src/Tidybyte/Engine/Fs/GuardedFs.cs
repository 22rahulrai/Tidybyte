using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Tidybyte.Platform;

namespace Tidybyte.Engine.Fs;

/// <summary>
/// File-system guard for everything Tidybyte removes.
/// <list type="bullet">
/// <item><see cref="RealPath"/> refuses any path that passes through a junction, symlink,
/// mount point or substituted drive.</item>
/// <item><see cref="TryDelete"/> pins the entry with one open handle, asks Windows where that
/// handle really is, and deletes through the same handle. Nothing can be swapped in between.</item>
/// <item><see cref="IsProtected"/> is the last line of defence for top-level folders.</item>
/// </list>
/// </summary>
public static class GuardedFs
{
    /// <summary>
    /// The canonical location of <paramref name="path"/>, or null when it is missing, is a
    /// link itself, or is reached through one.
    /// </summary>
    public static string? RealPath(string path)
    {
        string asked;
        try { asked = Path.GetFullPath(path); }
        catch { return null; }

        if (!NoLinksAlong(asked)) return null;

        using var pin = Pin.Open(asked, deleteAccess: false);
        var real = pin?.Location();
        if (real is null) return null;

        // A substituted or remapped drive lands on another root; anything else that slipped
        // past the walk shows up as a different number of folders.
        if (!SameRoot(asked, real) || Depth(asked) != Depth(real)) return null;
        return real;
    }

    /// <summary>True when <paramref name="candidate"/> is <paramref name="root"/> or lies below it.</summary>
    public static bool IsWithin(string candidate, string root)
    {
        var c = Bare(candidate);
        var r = Bare(root);
        if (!c.StartsWith(r, StringComparison.OrdinalIgnoreCase)) return false;
        return c.Length == r.Length || r.EndsWith('\\') || c[r.Length] == '\\';
    }

    /// <summary>
    /// Removes one file or one empty folder, but only when Windows confirms it lives inside
    /// <paramref name="root"/>. A link is removed as itself, never followed. Read-only files
    /// go too. A folder that still has content is left in place and false is returned.
    /// </summary>
    public static bool TryDelete(string path, string root)
    {
        try
        {
            using var pin = Pin.Open(Path.GetFullPath(path), deleteAccess: true);
            if (pin?.Location() is not { } real || !IsWithin(real, root)) return false;
            return pin.MarkForDelete();
        }
        catch { return false; }
    }

    private static readonly Lazy<string[]> ProtectedRoots = new(() => new[]
    {
        Env.WinDir,
        Path.Combine(Env.WinDir, "System32"),
        Env.UserProfile,
        Path.GetDirectoryName(Env.UserProfile) ?? "",
        Path.Combine(Env.SystemDrive, "Program Files"),
        Path.Combine(Env.SystemDrive, "Program Files (x86)"),
        Env.ProgramData,
        Env.LocalAppData,
        Env.AppData,
        Env.Temp,
        Env.ResolveUser("DOWNLOADS"),
        Env.ResolveUser("DOCUMENTS"),
        Env.ResolveUser("DESKTOP"),
        Env.ResolveUser("PICTURES"),
        Env.ResolveUser("VIDEOS"),
        Env.ResolveUser("MUSIC"),
    }.Where(s => !string.IsNullOrEmpty(s)).Select(Normalize).ToArray());

    private static string Normalize(string p)
    {
        try { return Path.GetFullPath(p).TrimEnd('\\'); }
        catch { return p.TrimEnd('\\'); }
    }

    /// <summary>
    /// Last line of defence: a drive root or a top-level personal / system folder is never
    /// cleaned as a whole, whatever a rule or scanner says.
    /// </summary>
    public static bool IsProtected(string path)
    {
        var n = Normalize(path);
        if (n.Length <= 3) return true;
        foreach (var p in ProtectedRoots.Value)
            if (string.Equals(p, n, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    // ---- path helpers -------------------------------------------------------------------

    private static string Bare(string p) => p.Length > 3 ? p.TrimEnd('\\') : p;

    private static int Depth(string p) =>
        Bare(p).Split('\\', StringSplitOptions.RemoveEmptyEntries).Length;

    private static bool SameRoot(string a, string b) =>
        string.Equals(Path.GetPathRoot(a), Path.GetPathRoot(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Walks from the entry up to the drive root. The entry must carry no reparse data at all;
    /// a parent may (OneDrive folders do) as long as it is not a link to somewhere else.
    /// </summary>
    private static bool NoLinksAlong(string full)
    {
        try
        {
            if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) return false;
            var root = Path.GetPathRoot(full);
            for (var dir = Path.GetDirectoryName(full);
                 dir is not null && !string.Equals(dir, root, StringComparison.OrdinalIgnoreCase);
                 dir = Path.GetDirectoryName(dir))
            {
                if (new DirectoryInfo(dir).LinkTarget is not null) return false;
            }
            return true;
        }
        catch { return false; }
    }

    /// <summary>Win32 "\\?\" form so long paths and trailing dots/spaces open as written.</summary>
    private static string Extended(string full) =>
        full.StartsWith(@"\\?\", StringComparison.Ordinal) ? full
        : full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full[2..]
        : @"\\?\" + full;

    private static string Plain(string reported) =>
        reported.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? @"\\" + reported[8..]
        : reported.StartsWith(@"\\?\", StringComparison.Ordinal) ? reported[4..]
        : reported;

    // ---- the pinned handle --------------------------------------------------------------

    /// <summary>One open handle on the entry itself (links are opened, not followed).</summary>
    private sealed class Pin : IDisposable
    {
        private readonly SafeFileHandle _handle;
        private Pin(SafeFileHandle handle) => _handle = handle;

        public static Pin? Open(string full, bool deleteAccess)
        {
            var access = Win32.ReadAttributes | (deleteAccess ? Win32.Delete | Win32.WriteAttributes : 0u);
            var h = Win32.CreateFileW(Extended(full), access, Win32.ShareEverything, IntPtr.Zero,
                Win32.OpenExisting, Win32.BackupSemantics | Win32.OpenReparsePoint, IntPtr.Zero);
            if (!h.IsInvalid) return new Pin(h);
            h.Dispose();
            return null;
        }

        /// <summary>Where Windows says the handle points, without trailing separator.</summary>
        public string? Location()
        {
            uint capacity = 512;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var buffer = new char[capacity];
                var written = Win32.GetFinalPathNameByHandleW(_handle, buffer, capacity, 0);
                if (written == 0) return null;
                if (written < capacity) return Bare(Plain(new string(buffer, 0, (int)written)));
                capacity = written + 1; // too small: the return value is the size it needs
            }
            return null;
        }

        /// <summary>
        /// POSIX-style delete (the name goes away at once, read-only ignored); file systems
        /// without it (FAT, some shares) fall back to the classic flag.
        /// </summary>
        public bool MarkForDelete()
        {
            var modern = new Win32.DispositionEx
            {
                Flags = Win32.DispDelete | Win32.DispPosix | Win32.DispIgnoreReadOnly,
            };
            if (Win32.SetFileInformationByHandle(_handle, Win32.FileDispositionInfoEx,
                    ref modern, (uint)Marshal.SizeOf<Win32.DispositionEx>()))
                return true;

            var classic = new Win32.Disposition { DeleteFile = 1 };
            return Win32.SetFileInformationByHandle(_handle, Win32.FileDispositionInfo,
                ref classic, (uint)Marshal.SizeOf<Win32.Disposition>());
        }

        public void Dispose() => _handle.Dispose();
    }

    private static class Win32
    {
        public const uint Delete = 0x0001_0000;
        public const uint ReadAttributes = 0x0080;
        public const uint WriteAttributes = 0x0100;
        public const uint ShareEverything = 0x7;            // read | write | delete
        public const uint OpenExisting = 3;
        public const uint BackupSemantics = 0x0200_0000;    // needed to open folders
        public const uint OpenReparsePoint = 0x0020_0000;   // open the link, not its target

        public const int FileDispositionInfo = 4;
        public const int FileDispositionInfoEx = 21;
        public const uint DispDelete = 0x01;
        public const uint DispPosix = 0x02;
        public const uint DispIgnoreReadOnly = 0x10;

        [StructLayout(LayoutKind.Sequential)]
        public struct DispositionEx { public uint Flags; }

        [StructLayout(LayoutKind.Sequential)]
        public struct Disposition { public byte DeleteFile; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern SafeFileHandle CreateFileW(string fileName, uint desiredAccess,
            uint shareMode, IntPtr securityAttributes, uint creationDisposition,
            uint flagsAndAttributes, IntPtr templateFile);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern uint GetFinalPathNameByHandleW(SafeFileHandle file,
            [Out] char[] filePath, uint filePathLength, uint flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetFileInformationByHandle(SafeFileHandle file, int infoClass,
            ref DispositionEx info, uint size);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetFileInformationByHandle(SafeFileHandle file, int infoClass,
            ref Disposition info, uint size);
    }
}
