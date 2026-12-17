namespace Barohaka.Core.Aim;

/// <summary>
/// The commands a bot's cursor has on their way to a turret (docs/adr/0025). The AI runs after the bot's own use of the
/// periscope (AICharacter.Update), and the periscope sends the turret the rotation it worked out at its last use before
/// reading the cursor anew (Controller.SecondaryUse): what the AI asks in tick N reaches the periscope in N+1 and the
/// turret's spring in the update of N+2. Two commands are in flight whenever the AI decides (the player's lock has one).
/// </summary>
public sealed class CommandsInFlight
{
    /// <summary>Commands on their way when the AI decides.</summary>
    public const int Count = 2;

    /// <summary>How long after the AI decides its command moves the barrel, seconds.</summary>
    public const float DelaySeconds = Count * AimRules.CommandDelaySeconds;

    private float older, newer;
    private int known;

    /// <summary>Nothing known in flight (another operator, a gap).</summary>
    public void Clear() => known = 0;

    /// <summary>The command sent this tick (the visor's, or the game's own cursor when the visor did not steer).</summary>
    public void Push(float command)
    {
        (older, newer) = (newer, command);
        known = Math.Min(known + 1, Count);
    }

    /// <summary>
    /// The AI's step, before this tick's command joins the flight: the command for when it lands, toward
    /// <paramref name="reference"/> (world angle and rate; none without one), and the barrel a round released at the
    /// turret's next use leaves with. Then <see cref="Push"/> the command actually sent.
    /// </summary>
    public (float? Command, BarrelState NextShot) Plan(in TurretDynamics dynamics, BarrelState barrel, Steering? reference)
    {
        float? command = reference is { } steering
            ? BarrelController.Command(dynamics, WhenCommandLands(dynamics, barrel), -steering.Angle, -steering.Rate)
            : null;
        return (command, AtNextShot(dynamics, barrel));
    }

    /// <summary>
    /// The barrel when a command decided now takes effect: after both commands in flight. With only the newest known,
    /// the older is taken to be the same (the cursor rarely jumps in a tick); with none, the barrel as it is.
    /// </summary>
    private BarrelState WhenCommandLands(in TurretDynamics dynamics, BarrelState barrel) => known switch
    {
        0 => barrel,
        1 => dynamics.Step(dynamics.Step(barrel, newer), newer),
        _ => dynamics.Step(dynamics.Step(barrel, older), newer),
    };

    /// <summary>The barrel a round leaves with at the turret's next use: after the oldest command in flight.</summary>
    private BarrelState AtNextShot(in TurretDynamics dynamics, BarrelState barrel) => known switch
    {
        0 => barrel,
        1 => dynamics.Step(barrel, newer),
        _ => dynamics.Step(barrel, older),
    };
}
