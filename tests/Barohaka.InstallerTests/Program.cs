using Barohaka.Tests.Runner;

return TestRunner.Run(typeof(Program).Assembly, args.Length > 0 ? args[0] : null);
