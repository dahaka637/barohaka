using System.Numerics;
using Barohaka.Core.Mathematics;

namespace Barohaka.Core.Ballistics;

/// <summary>Everything needed to aim one shot at one moving target.</summary>
/// <param name="Launcher">The weapon.</param>
/// <param name="Shot">The round.</param>
/// <param name="Target">The target's predicted motion, starting now.</param>
/// <param name="TimeOffset">Seconds between "now" and the moment the round leaves the barrel (network latency).</param>
/// <param name="HorizonSeconds">Longest flight considered.</param>
/// <param name="SubmergedFraction">1 underwater (outside hulls), 0 in dry air.</param>
/// <param name="WarmFlightTime">Flight time of the previous solution for this target, or a negative value for none.</param>
/// <param name="BurstReach">A round with a time fuse (the flak bolt) bursts at the horizon and throws fragments on, this
/// far beyond the burst point, sim units; 0 for rounds that do not.</param>
/// <param name="Medium">When the flight passes between water and air: how submerged a round is at a point (world sim
/// units), 0 in dry air to 1 underwater, as the game decides it each tick (with its one-tick delay,
/// <see cref="FlightIntegrator.SubmergedOnStep"/>); it replaces <paramref name="SubmergedFraction"/> and the flight is
/// simulated. Null when the whole flight is in one medium.</param>
/// <param name="WarmAngle">Launch angle of the previous solution for this target (a hit, or one outside the arc), or NaN:
/// a curved flight's search starts from it when it agrees with the straight seed.</param>
/// <param name="AcceptMiss">A curved flight's search that runs out of steps still hits when its best round passes this
/// close, sim units (half the target's hit radius, say); else only a near-exact meeting counts.</param>
public readonly record struct AimRequest(
    Launcher Launcher,
    ShotModel Shot,
    TargetMotion Target,
    float TimeOffset,
    float HorizonSeconds,
    float SubmergedFraction = 1f,
    float WarmFlightTime = -1f,
    float BurstReach = 0f,
    Func<Vector2, float>? Medium = null,
    float WarmAngle = float.NaN,
    float AcceptMiss = InterceptSolver.CurvedMissTolerance);
