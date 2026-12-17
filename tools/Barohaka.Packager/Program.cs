using Barohaka.Packager;

// The repository is two levels above this tool's project; the driver script passes it explicitly.
string repository = args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..");
var commands = new Commands(repository, Console.Out);
return args.FirstOrDefault() switch
{
    "refs" => commands.Refs(),
    "verify" => commands.Verify(),
    "package" when args.Length > 2 => commands.Package(args[2]),
    "install" => commands.Install(),
    _ => Usage(),
};

static int Usage()
{
    Console.WriteLine("usage: Barohaka.Packager refs <repository> | verify <repository> | package <repository> <version> | install <repository>");
    return 2;
}
