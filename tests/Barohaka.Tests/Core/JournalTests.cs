using System.Text.Json;
using Barohaka.Core.Diagnostics;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class JournalTests
{
    [Test]
    public static void SessionHeader_ComesFirst_AndLinesAreJson()
    {
        string folder = Folder();
        using (var journal = new Journal(folder, () => 12.5))
        {
            journal.Session("1.15.40.0", "3.0.0");
            journal.Write("lock", "aim", "said \"go\"\\ then\nwent");
        }
        string[] lines = File.ReadAllLines(Path.Combine(folder, Journal.FileName));
        Check.Equal(2, lines.Length);
        using JsonDocument header = JsonDocument.Parse(lines[0]);
        Check.Equal("session", header.RootElement.GetProperty("k").GetString());
        Check.Equal("game 1.15.40.0, mod 3.0.0", header.RootElement.GetProperty("m").GetString());
        using JsonDocument line = JsonDocument.Parse(lines[1]);
        Check.Equal("said \"go\"\\ then\nwent", line.RootElement.GetProperty("m").GetString());
        Check.Near(12.5f, (float)line.RootElement.GetProperty("t").GetDouble(), 1e-6f);
        Check.Equal("aim", line.RootElement.GetProperty("a").GetString());
    }

    [Test]
    public static void Rotates_AtMaxBytes_KeepingThree()
    {
        string folder = Folder();
        using (var journal = new Journal(folder, () => 0, maxBytes: 1000, keep: 3))
        {
            for (int i = 0; i < 200; i++)
            {
                journal.Write("k", "a", new string('x', 40));
            }
        }
        string[] files = Directory.GetFiles(folder).Select(Path.GetFileName).Order().ToArray()!;
        Check.Equal(string.Join(",", new[] { Journal.FileName, Journal.FileName + ".1", Journal.FileName + ".2" }.Order()), string.Join(",", files));
        foreach (string file in files)
        {
            Check.AtMost(1000 + 200, new FileInfo(Path.Combine(folder, file)).Length, file);
        }
    }

    [Test]
    public static void Flush_WritesBufferedLines_OnlyEveryTwoSeconds()
    {
        string folder = Folder();
        double now = 0;
        using var journal = new Journal(folder, () => now);
        journal.Write("k", "a", "one");
        journal.FlushIfDue();
        string path = Path.Combine(folder, Journal.FileName);
        Check.Equal(1, Read(path).Length, "the first line is written at once");
        now = 1;
        journal.Write("k", "a", "two");
        journal.FlushIfDue();
        Check.Equal(1, Read(path).Length, "within two seconds it waits");
        now = 2.5;
        journal.FlushIfDue();
        Check.Equal(2, Read(path).Length);
    }

    private static string[] Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    private static string Folder()
    {
        string folder = Path.Combine(Path.GetTempPath(), "barohaka-journal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }
}
