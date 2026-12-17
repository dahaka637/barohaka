using Barohaka.Core.Aim;
using Barohaka.Core.Diagnostics;
using Barohaka.Core.Resilience;
using Barohaka.Visor;
using Barohaka.World;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace Barohaka.Gunnery;

/// <summary>
/// The bots' gunnery with the visor (docs/adr/0025), where the game runs the AI (the server; the game itself alone). The
/// game's turret AI runs whole; around one call of it for a bot with the visor this keeps the scope (which turret, which
/// bot), answers the range the bot engages at, gives the game's pointing check the solved shot, and after the call
/// steers the barrel and holds back a shot that would miss. Anything it throws counts against a breaker: open, the game's
/// AI runs untouched.
/// </summary>
internal sealed class BotGunnery(WorldFrame frame, Journal journal, Action<string, Exception> error)
{
    /// <summary>A turret no bot has worked for this long, seconds, forgets its target (the gunner stays for the round).</summary>
    private const double IdleSeconds = 5;

    private readonly Dictionary<Turret, TurretGunner> turrets = [];
    private readonly List<Turret> idle = [];
    private readonly Dictionary<Character, HandGunner> hands = [];
    private readonly List<Character> resting = [];
    private readonly CircuitBreaker breaker = new();
    private TurretGunner? scope;
    private Character? scopeBot;
    private bool reached;

    /// <summary>A bot with the visor's buff (the buff is only ever there or not).</summary>
    public static bool Buffed(Character character) =>
        character.IsBot && character.CharacterHealth?.GetAfflictionStrengthByIdentifier(EnhancedVision.Affliction) > 0f;

    /// <summary>This game runs the bots' AI: alone or as the server, never a multiplayer client.</summary>
    private static bool RunsTheAi => GameMain.NetworkMember is not { IsClient: true };

    /// <summary>A bot starts working <paramref name="turret"/>: the scope opens when it has the visor.</summary>
    public void Enter(Turret turret, Character bot)
    {
        Close();
        double now = Timing.TotalTime;
        try
        {
            if (RunsTheAi && breaker.Allows(now) && Buffed(bot))
            {
                if (!turrets.TryGetValue(turret, out TurretGunner? gunner))
                {
                    turrets[turret] = gunner = new TurretGunner(turret, frame);
                }
                (scope, scopeBot) = (gunner, bot);
            }
        }
        catch (Exception e)
        {
            Fail(now, e);
        }
    }

    /// <summary>The AI range <paramref name="bot"/> engages at with <paramref name="turret"/>: half again inside the scope.</summary>
    public float Range(Turret turret, Character bot) => GunneryRules.EffectiveRange(turret.AIRange, scope?.Turret == turret && scopeBot == bot);

    /// <summary>The game's pointing check inside the scope: from here its target is final; it measures the solved shot instead.</summary>
    public void Pointing(Turret turret, ref Vector2 targetPos)
    {
        if (scope is not { } gunner || gunner.Turret != turret || scopeBot is not { } bot)
        {
            return;
        }
        reached = true;
        double now = Timing.TotalTime;
        try
        {
            if (gunner.Aim(bot, now, out Vector2? point) && point is { } solved)
            {
                targetPos = solved;
            }
        }
        catch (Exception e)
        {
            Fail(now, e);
        }
    }

    /// <summary>
    /// The call ends normally: when the game reached its aiming step, the barrel is steered and the shot judged; when it
    /// did not (no target for now), its own cursor is put back where it left it.
    /// </summary>
    public void Leave(Turret turret, Character bot)
    {
        if (scope is not { } gunner || gunner.Turret != turret || scopeBot != bot)
        {
            return;
        }
        double now = Timing.TotalTime;
        try
        {
            if (reached)
            {
                gunner.Steer(bot, now);
            }
            else
            {
                gunner.Pass(bot, now);
            }
        }
        catch (Exception e)
        {
            Fail(now, e);
        }
    }

    /// <summary>
    /// After the game's attack step of <paramref name="combat"/>: a bot with the visor holding a ranged weapon aims it along
    /// the solved shot at its enemy (the game still decides when to fire).
    /// </summary>
    public void Attacked(AIObjectiveCombat combat)
    {
        double now = Timing.TotalTime;
        Character bot = combat.character;
        if (!RunsTheAi || !breaker.Allows(now) || !Buffed(bot) || combat.Enemy is not { Removed: false, IsDead: false } enemy
            || combat.Weapon?.GetComponent<RangedWeapon>() is not { } weapon || weapon.Item.body is null)
        {
            return;
        }
        try
        {
            if (!hands.TryGetValue(bot, out HandGunner? gunner))
            {
                hands[bot] = gunner = new HandGunner(frame);
            }
            gunner.Aim(bot, weapon, enemy, now);
        }
        catch (Exception e)
        {
            Fail(now, e);
        }
    }

    /// <summary>The call is over, however it ended.</summary>
    public void Close()
    {
        scope = null;
        scopeBot = null;
        reached = false;
    }

    /// <summary>
    /// Once a tick: a turret no bot works any more forgets its target (and goes with its item); a bot done fighting is
    /// forgotten.
    /// </summary>
    public void Prune(double now)
    {
        idle.Clear();
        foreach (var (turret, gunner) in turrets)
        {
            if (now - gunner.LastUsed > IdleSeconds || turret.Item.Removed)
            {
                gunner.End();
                if (turret.Item.Removed)
                {
                    idle.Add(turret);
                }
            }
        }
        foreach (Turret turret in idle)
        {
            turrets.Remove(turret);
        }
        resting.Clear();
        foreach (var (bot, gunner) in hands)
        {
            if (now - gunner.LastUsed > IdleSeconds || bot.Removed)
            {
                resting.Add(bot);
            }
        }
        foreach (Character bot in resting)
        {
            hands.Remove(bot);
        }
    }

    /// <summary>A new round, or the mod stopping: nothing kept.</summary>
    public void Reset()
    {
        foreach (TurretGunner gunner in turrets.Values)
        {
            gunner.End();
        }
        turrets.Clear();
        hands.Clear();
        Close();
        breaker.Reset();
    }

    /// <summary>A failure inside the game's AI call: logged, counted; the scope closes so the rest of the call is the game's alone.</summary>
    private void Fail(double now, Exception e)
    {
        Close();
        error("gunnery", e);
        if (breaker.RecordFailure(now, e.Message))
        {
            journal.Write("gunnery", "breaker", $"{breaker.State}: {e.Message}");
        }
    }
}
