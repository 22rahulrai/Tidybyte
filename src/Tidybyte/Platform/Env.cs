namespace Tidybyte.Platform;

public static class Env
{
    public static string UserProfile => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public static string ProgramData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
    public static string WinDir => Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    public static string SystemDrive => Path.GetPathRoot(WinDir) ?? "C:\\";
    public static string Temp => Path.GetTempPath();

    public static string TidybyteData => Path.Combine(LocalAppData, "Tidybyte");
    public static string ResumeDir => Path.Combine(TidybyteData, "resume");

    public static string ResolveEnv(string name) => name.ToUpperInvariant() switch
    {
        "TEMP" => Temp,
        "TMP" => Temp,
        "WINDIR" => WinDir,
        "LOCALAPPDATA" => LocalAppData,
        "APPDATA" => AppData,
        "PROGRAMDATA" => ProgramData,
        "USERPROFILE" => UserProfile,
        "SYSTEMDRIVE" => SystemDrive.TrimEnd('\\'),
        _ => Environment.GetEnvironmentVariable(name) ?? ""
    };

    public static string ResolveUser(string name)
    {
        var folder = name.ToUpperInvariant() switch
        {
            "DOWNLOADS" => Path.Combine(UserProfile, "Downloads"),
            "DESKTOP" => Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            "DOCUMENTS" => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "PICTURES" => Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            "VIDEOS" => Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            "MUSIC" => Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            _ => ""
        };
        return folder;
    }

    public static void EnsureDataDir()
    {
        Directory.CreateDirectory(TidybyteData);
        Directory.CreateDirectory(ResumeDir);
    }

    public static bool IsElevated()
    {
        try
        {
            using var id = System.Security.Principal.WindowsIdentity.GetCurrent();
            var p = new System.Security.Principal.WindowsPrincipal(id);
            return p.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }
}
