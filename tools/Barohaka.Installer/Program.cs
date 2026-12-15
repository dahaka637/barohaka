using Barohaka.Installer;

// Usage: Barohaka.Installer <status|baseline|stage <version>|install|check|restore|package <version>> [repository]
string command = args.Length > 0 ? args[0] : "status";
string repository = args.Length > 2 ? args[2] : FindRepository();
var operations = new Operations(new Layout(repository), Console.Out);
try
{
    return command switch
    {
        "status" => operations.Status(),
        "baseline" => operations.Baseline(),
        "stage" => operations.Stage(args.Length > 1 ? args[1] : "0.0.0"),
        "install" => operations.Install(),
        "check" => operations.Check(),
        "restore" => operations.Restore(),
        "package" => operations.Package(args.Length > 1 ? args[1] : "0.0.0"),
        _ => Usage(),
    };
}
catch (Exception e)
{
    Console.WriteLine($"error: {e.Message}");
    return 1;
}

static int Usage()
{
    Console.WriteLine("usage: barohaka <status|baseline|stage VERSION|install|check|restore|package VERSION>");
    return 2;
}

static string FindRepository()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, "Directory.Build.props")) && Directory.Exists(Path.Combine(dir.FullName, "src")))
        {
            return dir.FullName;
        }
    }
    return Directory.GetCurrentDirectory();
}
