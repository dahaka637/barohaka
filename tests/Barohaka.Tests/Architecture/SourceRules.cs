using System.Text.RegularExpressions;
using Barohaka.Tests.Fixtures;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Architecture;

/// <summary>
/// The hard rules of the design (§7), read from the sources: a rule broken fails the build of the tests, not a review.
/// Paths are relative to src/ with forward slashes.
/// </summary>
public static class SourceRules
{
    private const int MaxLines = 300;

    /// <summary>Files allowed past <see cref="MaxLines"/>, each with the reason. Empty is the goal.</summary>
    private static readonly Dictionary<string, string> LongFiles = new(StringComparer.Ordinal);

    private static readonly Regex Partial = new(@"\bpartial\s+(class|struct|record|interface)\b", RegexOptions.Compiled);
    private static readonly Regex Feature = new(@"Barohaka\.Client\.Features\.(\w+)", RegexOptions.Compiled);
    private static readonly string[] GameNamespaces = ["using Barotrauma", "using Microsoft.Xna", "using HarmonyLib", "using FarseerPhysics"];
    private static readonly string[] Reflection = ["BindingFlags", "AccessTools", ".GetField(", ".GetMethod(", ".GetProperty(", ".GetNestedType(", "Type.GetType("];

    [Test]
    public static void Files_AtMost300Lines() =>
        Each(s => s.Lines.Length <= MaxLines || LongFiles.ContainsKey(s.Path), s => $"{s.Lines.Length} lines");

    [Test]
    public static void NoConditionalCompilation() =>
        Each(s => !s.Lines.Any(line => line.TrimStart().StartsWith("#if", StringComparison.Ordinal)), _ => "#if: one folder per side instead");

    [Test]
    public static void NoPartialTypes() => Each(s => !Partial.IsMatch(s.Text), _ => "partial type: split by responsibility instead");

    [Test]
    public static void Core_UsesOnlyTheBcl() =>
        Each(s => !s.Path.StartsWith("Barohaka.Core/", StringComparison.Ordinal) || !GameNamespaces.Any(s.Text.Contains), _ => "the core uses the game");

    [Test]
    public static void Reflection_OnlyInBindingsAndHooks() =>
        Each(s => s.Path.Contains("/Bindings/") || s.Path.Contains("/Hooks/") || s.Path.EndsWith("/LinkCheck.cs", StringComparison.Ordinal)
            || !Reflection.Any(s.Text.Contains), _ => "reflection outside Bindings/ and Hooks/");

    [Test]
    public static void Harmony_OnlyInHooksBindingsAndRuntimes() =>
        // Patches only in Hooks/ (the runtimes take Harmony from the game); its AccessTools is the reflection of Bindings/.
        Each(s => s.Path.Contains("/Hooks/") || s.Path.Contains("/Bindings/") || s.Path.EndsWith("Runtime.cs", StringComparison.Ordinal) || !s.Text.Contains("HarmonyLib"),
            _ => "Harmony outside Hooks/, Bindings/ and the runtimes");

    [Test]
    public static void Layers() => Each(s => LayerViolation(s) is null, s => LayerViolation(s)!);

    [Test]
    public static void NoColorLiteralsOutsideTheme() =>
        Each(s => IsThemeOrPen(s.Path) || !s.Text.Contains("new Color("), _ => "a colour literal outside the theme and the pen");

    [Test]
    public static void NoWorldScansOutsideWorld() =>
        Each(s => s.Path.Contains("/World/") || !(s.Text.Contains("Character.CharacterList") || s.Text.Contains("Item.ItemList")),
            _ => "a scan of the game's lists outside World/");

    [Test]
    public static void OfficialHooks_CheckTheRuntimeIsAlive()
    {
        // The game cannot take an official hook back (its DeregisterHook removes nothing): each body must go through
        // the runtime's Guard, which checks the runtime is alive and catches what the body throws.
        var unguarded = Sources.Value.SelectMany(s => s.Lines.Where(l => l.Contains("RegisterHook<") && !l.Contains("Guard(")).Select(_ => s.Path)).ToList();
        Check.True(unguarded.Count == 0, "unguarded official hooks: " + string.Join(", ", unguarded));
    }

    [Test]
    public static void RuntimeStart_CatchesEverything()
    {
        // The start runs in the game's queue of actions after loading: an exception escaping it skips the rest of that queue.
        var bare = Sources.Value.Where(s => s.Path.EndsWith("Runtime.cs", StringComparison.Ordinal) && s.Text.Contains("Runtime? Start("))
            .Where(s =>
            {
                string start = s.Text[s.Text.IndexOf("Runtime? Start(", StringComparison.Ordinal)..];
                int end = start.IndexOf("\n    }", StringComparison.Ordinal);
                return !start[..end].Contains("Startup.Contained(");
            })
            .Select(s => s.Path).ToList();
        Check.True(bare.Count == 0, "runtime starts that let an exception out: " + string.Join(", ", bare));
    }

    [Test]
    public static void LineOfSight_PutBackAsFound()
    {
        // In multiplayer the line of sight is the server's (sent at round start), not the player's own setting.
        Each(s => !s.Text.Contains("Graphics.LosMode"), _ => "line of sight restored from the player's setting instead of what it was");
    }

    [Test]
    public static void FeaturesSkipRemovedCharacters()
    {
        // The frame's list is the tick's; the network removes characters after it and before the draw, and a removed
        // character's ragdoll answers with a red error in the game's console.
        var bare = Sources.Value.Where(s => s.Path.Contains("/Features/")).SelectMany(s => s.Lines
            .Select((line, i) => (line, i))
            .Where(l => l.line.Contains("Frame.Characters)") && !string.Join("\n", s.Lines.Skip(l.i).Take(4)).Contains("Removed"))
            .Select(l => $"{s.Path}:{l.i + 1}")).ToList();
        Check.True(bare.Count == 0, "loops over the frame's characters that keep removed ones: " + string.Join(", ", bare));
    }

    [Test]
    public static void NetworkHeaders_GoInBeforeAnythingThatCanFail()
    {
        // Without its headers the game reads a mod message's header as 32 bits: past the end on the server (the sender is
        // kicked for malformed data), a header with no handler on the client (the console opens). Handlers check alive.
        var late = Sources.Value.Where(s => s.Path.EndsWith("Runtime.cs", StringComparison.Ordinal) && s.Text.Contains("Startup.Compatible("))
            .Where(s =>
            {
                int compatible = s.Text.IndexOf("Startup.Compatible(", StringComparison.Ordinal);
                int register = s.Text.IndexOf("Net.Register(", StringComparison.Ordinal);
                return register < 0 || register > compatible || s.Text.LastIndexOf("RegisterHandler<", StringComparison.Ordinal) > compatible;
            })
            .Select(s => s.Path).ToList();
        Check.True(late.Count == 0, "network headers or handlers registered after the start can fail: " + string.Join(", ", late));
    }

    [Test]
    public static void WhatTheModRegisters_ItTakesBack()
    {
        bool Any(string text) => Sources.Value.Any(s => s.Text.Contains(text));
        Each(s => !s.Text.Contains("GUI.Canvas)") || s.Text.Contains("RectTransform.Parent = null"), _ => "a frame on the game's canvas never taken off");
        Check.True(!Any("RegisterCommand(") || Any("DeregisterCommand("), "a console command with no way out");
        Check.True(!Sources.Value.Any(s => s.Path.Contains("/Hooks/") && s.Text.Contains(".Patch(")) || Any("UnpatchSelf("), "Harmony patches never taken back");
    }

    private static string? LayerViolation(Source source)
    {
        string path = source.Path;
        var features = Feature.Matches(source.Text).Select(m => m.Groups[1].Value).Distinct().ToList();
        if (features.Count == 0)
        {
            return null;
        }
        if (path.Contains("/Platform/") || path.Contains("/Presentation/") || path.StartsWith("Barohaka.Core/", StringComparison.Ordinal))
        {
            return $"knows the feature {features[0]}";
        }
        const string root = "Client/Features/";
        int at = path.IndexOf(root, StringComparison.Ordinal);
        if (at >= 0)
        {
            string own = path[(at + root.Length)..].Split('/')[0];
            string? other = features.FirstOrDefault(f => f != own);
            return other is null ? null : $"the feature {own} knows the feature {other}";
        }
        return null;
    }

    private static bool IsThemeOrPen(string path)
    {
        string name = System.IO.Path.GetFileName(path);
        return path.Contains("/Presentation/") && (name.StartsWith("Theme", StringComparison.Ordinal) || name.StartsWith("Pen", StringComparison.Ordinal));
    }

    private static void Each(Func<Source, bool> rule, Func<Source, string> why)
    {
        var broken = Sources.Value.Where(s => !rule(s)).Select(s => $"{s.Path} ({why(s)})").ToList();
        Check.True(broken.Count == 0, string.Join("; ", broken));
    }

    private sealed record Source(string Path, string Text, string[] Lines);

    private static readonly Lazy<List<Source>> Sources = new(() =>
    {
        string src = Repo.Path("src");
        return Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Select(file => System.IO.Path.GetRelativePath(src, file).Replace('\\', '/'))
            .Where(path => !path.Contains("/obj/") && !path.Contains("/bin/"))
            .Select(path =>
            {
                string text = File.ReadAllText(System.IO.Path.Combine(src, path));
                return new Source(path, text, text.Split('\n'));
            })
            .ToList();
    });
}
