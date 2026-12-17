namespace Barohaka.Core.Aim;

/// <summary>
/// A bot's gunnery with the visor (docs/adr/0025): the game's turret AI keeps choosing the target, the ammunition and
/// when to fire; the visor gives it the reach and the predicted aim, and holds back a shot that would miss.
/// </summary>
public static class GunneryRules
{
    /// <summary>How much farther than the turret's own AI range a bot with the visor engages and fires.</summary>
    public const float RangeFactor = 1.5f;

    /// <summary>Share of the target's hit radius a round may pass the aim point by and still count as on target.</summary>
    public const float HitShare = 0.75f;

    /// <summary>The narrowest window, radians (half a degree): the barrel's own settling and the target's wiggle.</summary>
    public const float MinWindow = 0.5f * MathF.PI / 180f;

    /// <summary>The AI range a turret's operator engages at: the turret's own (its content's, or another mod's), half again with the visor.</summary>
    public static float EffectiveRange(float turretRange, bool buffed) => buffed ? turretRange * RangeFactor : turretRange;

    /// <summary>
    /// How far off the solved angle (radians) the barrel may be for a round fired now to strike: what the target covers at
    /// <paramref name="distance"/> (a share of its <paramref name="hitRadius"/>, plus a fused round's fragment reach), sim
    /// units; never under <see cref="MinWindow"/>, never over the turret's own tolerance <paramref name="maxWindow"/>.
    /// </summary>
    public static float FireWindow(float distance, float hitRadius, float burstReach, float maxWindow)
    {
        float reach = hitRadius * HitShare + burstReach;
        float window = distance > reach ? MathF.Atan(reach / distance) : maxWindow;
        return Math.Clamp(window, MinWindow, MathF.Max(maxWindow, MinWindow));
    }

    /// <summary>
    /// Whether to take back the shot the game asked for: only ever a shot it asked for, and only when a round would leave
    /// with it (<see cref="RoundLeaves"/>: winding up or reloading nothing leaves, and letting go would only lose the charge);
    /// held when there is no hit to be had, the line is blocked, or the barrel is more than <paramref name="window"/> off the
    /// solved angle.
    /// </summary>
    public static bool Veto(bool gameFires, bool roundLeaves, bool hit, bool blocked, float error, float window) =>
        gameFires && roundLeaves && (!hit || blocked || MathF.Abs(error) > window);

    /// <summary>
    /// Whether the trigger held now releases a round at the turret's next use, which comes after its next update
    /// (Turret.Update, then TryLaunch): the reload over by then, and the charge full after the update, which adds
    /// <paramref name="dt"/> times <paramref name="chargeRate"/> (1 + the operator's TurretChargeSpeed) while the trigger was
    /// <paramref name="trying"/> to charge this tick, and takes <paramref name="dt"/> away otherwise.
    /// </summary>
    public static bool RoundLeaves(float reload, float charge, float maxCharge, bool trying, float chargeRate, float dt)
    {
        if (reload - dt > 0f)
        {
            return false;
        }
        float next = trying ? charge + dt * chargeRate : charge - dt;
        return maxCharge <= 0f || next >= maxCharge;
    }

    /// <summary>
    /// Whether the visor's aim takes over the game's: a character in open water (a creature, a diver) with a round it can
    /// model. Someone inside a submarine (the game aims at the hull) and target items stay the game's.
    /// </summary>
    public static bool Takes(bool character, bool inSubmarine, bool shotKnown) => character && !inSubmarine && shotKnown;
}
