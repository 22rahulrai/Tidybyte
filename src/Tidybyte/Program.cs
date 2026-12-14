using System.Windows;
using Tidybyte.App;

namespace Tidybyte;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var parsed = ParseArgs(args);
        if (parsed.ShowHelp) { Console.WriteLine(HelpText); return 0; }
        if (parsed.ShowVersion) { Console.WriteLine("Tidybyte 0.1.0 (scaffold)"); return 0; }

        var app = new AppEntry
        {
            RulesDirOverride = parsed.RulesDir,
            Demo = parsed.Demo,
        };
        app.InitializeComponent();
        return app.Run();
    }

    private sealed record Args(bool ShowHelp, bool ShowVersion, string? RulesDir, bool Demo, string? ResumeFrom);

    private static Args ParseArgs(string[] args)
    {
        bool help = false, version = false, demo = false;
        string? rules = null, resume = null;
        for (int i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (a is "--help" or "-h") help = true;
            else if (a is "--version" or "-v") version = true;
            else if (a == "--demo") demo = true;
            else if (a == "--rules" && i + 1 < args.Length) rules = args[++i];
            else if (a.StartsWith("--rules=")) rules = a["--rules=".Length..];
            else if (a == "--resume-from" && i + 1 < args.Length) resume = args[++i];
            else if (a.StartsWith("--resume-from=")) resume = a["--resume-from=".Length..];
        }
        return new Args(help, version, rules, demo, resume);
    }

    private const string HelpText =
        "Tidybyte — Windows disk cleanup\n\n" +
        "Usage: Tidybyte [options]\n" +
        "  --help, -h           show this help\n" +
        "  --version, -v        show version\n" +
        "  --rules <dir>        load rules from <dir> instead of default\n" +
        "  --demo               start with fake findings for screenshots\n";
}
