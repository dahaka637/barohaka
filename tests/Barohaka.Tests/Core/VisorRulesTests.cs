using Barohaka.Core.Runtime;
using Barohaka.Tests.Runner;

namespace Barohaka.Tests.Core;

public static class VisorRulesTests
{
    [Test]
    public static void TheVisionRuns_OnlyWithTheVisorOnTheFace()
    {
        Check.True(VisorRules.GateOpen(playing: true, visorInGame: true, worn: true));
        Check.False(VisorRules.GateOpen(playing: true, visorInGame: true, worn: false), "carried, taken off, broken, or no character");
        Check.True(VisorRules.GateOpen(playing: true, visorInGame: false, worn: false), "a game without the visor's content never locks the vision away");
    }

    [Test]
    public static void OffTheGameScreen_NothingGatedRuns()
    {
        // Quitting to the menu fires no round hook: the gate closing is what turns the features off and cleans up.
        Check.False(VisorRules.GateOpen(playing: false, visorInGame: true, worn: true), "main menu or an editor, after quitting mid-round");
        Check.False(VisorRules.GateOpen(playing: false, visorInGame: false, worn: false), "even without the visor's content");
    }

    [Test]
    public static void EnhancedVision_NeedsTheSight_TheVisorAndLife()
    {
        Check.True(VisorRules.EnhancedVision(sightOn: true, worn: true, alive: true));
        Check.False(VisorRules.EnhancedVision(sightOn: false, worn: true, alive: true));
        Check.False(VisorRules.EnhancedVision(sightOn: true, worn: false, alive: true), "taken off with the vision on: gone at once");
        Check.False(VisorRules.EnhancedVision(sightOn: true, worn: true, alive: false));
    }

    [Test]
    public static void EnhancedVision_ABotHasItWhileItWearsTheVisor()
    {
        // A bot has no smart vision to switch on: worn is on.
        Check.True(VisorRules.EnhancedVision(sightOn: false, worn: true, alive: true, bot: true));
        Check.False(VisorRules.EnhancedVision(sightOn: false, worn: false, alive: true, bot: true), "no visor, no buff");
        Check.False(VisorRules.EnhancedVision(sightOn: false, worn: true, alive: false, bot: true), "dead");
        Check.False(VisorRules.EnhancedVision(sightOn: false, worn: true, alive: true, bot: false), "a player still needs the vision on");
    }
}
