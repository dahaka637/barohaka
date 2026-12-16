using Barohaka.Installer;
using Barohaka.Tests.Fixtures;
using Barohaka.Tests.Runner;

// The edition the build was made as (docs/adr/0015): tests of the other one are skipped.
string edition = ModPackage.EditionOf(Repo.Path("build", "Client", "Barohaka.Client.dll"))
    ?? throw new InvalidOperationException("build/Client/Barohaka.Client.dll carries no edition; build it with barohaka build");
Console.WriteLine($"game tests, {edition} edition");
return TestRunner.Run(typeof(Program).Assembly, args.Length > 0 ? args[0] : null, edition);
