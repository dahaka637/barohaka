using Barohaka.Tests.Runner;

Console.WriteLine("game tests");
return TestRunner.Run(typeof(Program).Assembly, args.Length > 0 ? args[0] : null);
