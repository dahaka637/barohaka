using Barohaka.Tests.Runner;
using Barohaka.Tests.Simulation;

namespace Barohaka.Tests.Core;

/// <summary>
/// A bot at a turret, the game's own AI against the visor's, flown through the game's order with the mod's own core
/// (<see cref="TurretAiSim"/>): rounds really fly and strike. Crew bots at weapons 20 (most jobs) and 65 (security); the
/// visor's buff adds 25. Set BAROHAKA_SIM_REPORT=1 to print the whole table.
/// </summary>
public static class BotGunnerySimulationTests
{
    private static readonly float[] Skills = [20f, 65f];

    private static (SimResult Game, SimResult Buff, SimResult Visor) Run(Gun gun, Scenario scenario, float skill, uint seed = 7) =>
        (TurretAiSim.Run(gun, scenario, Gunner.Game, skill, seed), TurretAiSim.Run(gun, scenario, Gunner.GameWithBuff, skill + 25f, seed),
         TurretAiSim.Run(gun, scenario, Gunner.Visor, skill + 25f, seed));

    [Test]
    public static void WithTheVisor_ABotHitsMovingCreatures_TheGamesAimMisses()
    {
        foreach (Scenario scenario in new[] { Targets.Crossing, Targets.FastCrossing, Targets.Circling, Targets.FromAMovingSub, Targets.RoughCrossing })
        {
            foreach (float skill in Skills)
            {
                var (game, buff, visor) = Run(Gun.Coilgun, scenario, skill);
                string at = $"coilgun, {scenario.Name}, weapons {skill}";
                Check.AtLeast(0.85f, visor.HitShare, $"{at}: the visor's rounds strike");
                Check.AtMost(0.3f, game.HitShare, $"{at}: the game's linear, skill-scaled lead misses");
                Check.AtMost(0.35f, buff.HitShare, $"{at}: the buff alone does not make the game's lead right");
            }
        }
    }

    [Test]
    public static void WithTheVisor_StillCreaturesAreHitAtLeastAsWell_EvenSwingingHard()
    {
        foreach (Scenario scenario in new[] { Targets.Still, Targets.RoughStill, Targets.Closing })
        {
            foreach (float skill in Skills)
            {
                var (game, _, visor) = Run(Gun.Coilgun, scenario, skill);
                Check.AtLeast(0.9f, visor.HitShare, $"coilgun, {scenario.Name}, weapons {skill}");
                Check.AtLeast(game.HitShare, visor.HitShare, $"coilgun, {scenario.Name}, weapons {skill}: no worse than the game's own aim");
            }
        }
    }

    [Test]
    public static void WithTheVisor_ABotEngagesPastTheGamesRange()
    {
        foreach (float skill in Skills)
        {
            var (game, _, visor) = Run(Gun.Coilgun, Targets.FarCrossing, skill);
            Check.Equal(0, game.Fired, "48 m is past the turret's own 35 m: the game never fires");
            Check.AtLeast(10f, visor.Fired, "inside the visor's 52.5 m it does");
            Check.AtLeast(0.9f, visor.HitShare);
        }
    }

    [Test]
    public static void TheRailgun_StrikesWhatItFiresAt()
    {
        foreach (Scenario scenario in new[] { Targets.Still, Targets.Crossing, Targets.Circling, Targets.FarCrossing, Targets.RoughStill })
        {
            var (_, _, visor) = Run(Gun.Railgun, scenario, 65f);
            Check.AtLeast(1f, visor.Fired, $"railgun, {scenario.Name}");
            Check.Equal(visor.Fired, visor.Hits, $"railgun, {scenario.Name}: a five-second reload is not wasted");
        }
    }

    [Test]
    public static void TheChaingun_SprayingNineDegrees_HitsMovingCreaturesSeveralTimesAsOften()
    {
        // Its rounds spread 9.5° (2.5 m either side at 30 m): no aim lands them all; over five draws of the spread, the visor
        // must not lose on a still creature and must hit moving ones far more often.
        foreach (Scenario scenario in new[] { Targets.Still, Targets.Crossing, Targets.Circling, Targets.FastCrossing })
        {
            int gameHits = 0, gameFired = 0, visorHits = 0, visorFired = 0;
            for (uint seed = 1; seed <= 5; seed++)
            {
                var (game, _, visor) = Run(Gun.Chaingun, scenario, 20f, seed);
                (gameHits, gameFired, visorHits, visorFired) = (gameHits + game.Hits, gameFired + game.Fired, visorHits + visor.Hits, visorFired + visor.Fired);
            }
            float gameShare = gameHits / (float)gameFired, visorShare = visorHits / (float)visorFired;
            if (scenario == Targets.Still)
            {
                Check.AtLeast(gameShare - 0.05f, visorShare, "chaingun, still: no worse than the game's own aim");
            }
            else
            {
                Check.AtLeast(MathF.Max(2f * gameShare, 0.25f), visorShare, $"chaingun, {scenario.Name}");
            }
        }
    }

    [Test]
    public static void TheVisor_WastesFewerRounds()
    {
        int gameMisses = 0, visorMisses = 0, gameHits = 0, visorHits = 0;
        foreach (Scenario scenario in Targets.All)
        {
            var (game, _, visor) = Run(Gun.Coilgun, scenario, 20f);
            (gameMisses, visorMisses) = (gameMisses + game.Fired - game.Hits, visorMisses + visor.Fired - visor.Hits);
            (gameHits, visorHits) = (gameHits + game.Hits, visorHits + visor.Hits);
        }
        Check.AtMost(gameMisses / 3f, visorMisses, "a third of the game's wasted rounds at most");
        Check.AtLeast(2f * gameHits, visorHits, "and twice its hits at least");
    }

    [Test]
    public static void TheVisorsAimStep_AllocatesNothing_AndCostsMicroseconds()
    {
        TurretAiSim.Run(Gun.Coilgun, Targets.Circling, Gunner.Visor, 45f); // the JIT's first pass
        foreach (Gun gun in new[] { Gun.Coilgun, Gun.Railgun, Gun.Chaingun })
        {
            SimResult run = TurretAiSim.Run(gun, Targets.Circling, Gunner.Visor, 45f);
            Check.Equal(0L, run.AiBytes, $"{gun.Name}: the solve, the plan and the veto allocate nothing a tick");
            // Generous for a shared CI runner; this machine measures 2 to 40 µs.
            Check.AtMost(0.5f, (float)(run.AiMilliseconds / run.AiTicks), $"{gun.Name}: milliseconds a tick");
        }
    }

    [Test]
    public static void Report()
    {
        if (Environment.GetEnvironmentVariable("BAROHAKA_SIM_REPORT") != "1")
        {
            return;
        }
        foreach (Gun gun in new[] { Gun.Coilgun, Gun.Railgun, Gun.Chaingun })
        {
            foreach (Scenario scenario in Targets.All)
            {
                foreach (float skill in Skills)
                {
                    var (g, b, v) = Run(gun, scenario, skill);
                    Console.WriteLine($"{gun.Name,-8} {scenario.Name,-18} weapons {skill,3}: game {g.Hits,3}/{g.Fired,-3} | +buff {b.Hits,3}/{b.Fired,-3} | visor {v.Hits,3}/{v.Fired,-3}"
                        + $" first hit {g.FirstHit:0.0}/{b.FirstHit:0.0}/{v.FirstHit:0.0} s, {v.AiMilliseconds * 1000 / Math.Max(1, v.AiTicks):0} µs a tick");
                }
            }
        }
    }
}
