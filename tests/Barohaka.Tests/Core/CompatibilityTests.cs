using Barohaka.Core.Runtime;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class CompatibilityTests
{
    [Test]
    public static void Report_NamesEveryMissingMember_InOneLine()
    {
        string report = Compatibility.Report(["Barotrauma.Sonar::zoom: MissingFieldException", "Barotrauma.GameScreen::Update: MissingMethodException"],
            builtFor: "1.15.40.0", runningOn: "1.16.0.0");
        Check.False(report.Contains('\n'), "one line: the log lets one through per area at a time");
        Check.True(report.Contains("Sonar::zoom") && report.Contains("GameScreen::Update"), report);
        Check.True(report.Contains("2 references") && report.Contains("1.15.40.0") && report.Contains("1.16.0.0") && report.Contains("stays off"), report);
    }
}
