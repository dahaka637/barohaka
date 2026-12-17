using Barohaka.Client.Features.Intel.Hud;
using Barohaka.Client.Platform;
using Barohaka.Client.Platform.Bindings;
using Barohaka.Client.World.Intel;
using Barohaka.Core.Runtime;
using Barohaka.Core.Settings;
using Barotrauma;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Intel;

/// <summary>A mission target with its words: where it lies (for an item: on the floor, in a container, on someone) and its title (kind and name).</summary>
internal readonly record struct Wanted(MissionTarget Target, string Where, string Title);

/// <summary>
/// The visor's intelligence, while smart vision is on (V3): armed detonators with their time, what they hold and how far
/// it reaches; every mission target exactly where it is, with where it lies and the distance; the escort missions'
/// rebels, outlined apart by the vision and tagged over the head. Scanned four times a second; the drawing reuses the
/// scan. Publishes the marked characters and items (<see cref="ClientContext.Intel"/>).
/// </summary>
internal sealed class IntelFeature(ClientContext context) : Feature, ITicked, IHudDrawer
{
    private const double ScanSeconds = 0.25;

    private readonly IntelWords words = new(context.Texts);
    private readonly Detonators detonators = new();
    private readonly MissionTargets missions = new();
    private readonly List<Wanted> wanted = [];
    private readonly Dictionary<(Entity Owner, bool Dead), string> wheres = [];
    private readonly Dictionary<(TargetKind, string), string> titles = [];
    private readonly IntelHud hud = new(context);
    private double nextScan;
    private bool active;

    public override string Name => "intel";

    public override bool IsWanted(ModSettings settings) => true;

    protected internal override void OnDisable() => Clear();

    /// <summary>Paused by its breaker: its marks go (the vision would keep outlining old rebels).</summary>
    protected internal override void OnPaused() => Clear();

    protected internal override void OnRoundChanged()
    {
        Clear();
        detonators.Clear();
        wheres.Clear();
        titles.Clear();
    }

    public void Tick(ClientContext context, float deltaTime)
    {
        if (Character.Controlled is not { } me || !context.SmartVisionOn || Screen.Selected != GameMain.GameScreen)
        {
            if (active)
            {
                Clear(); // the marks go with the vision at once
            }
            return;
        }
        double now = Timing.TotalTime;
        if (now < nextScan)
        {
            return;
        }
        nextScan = now + ScanSeconds;
        active = true;
        if (words.Refresh())
        {
            wheres.Clear();
            titles.Clear();
            detonators.ForgetWords();
        }
        detonators.Scan(now, words.Empty);
        ScanWanted(me);
        ScanRebels(me);
    }

    public void Plan(HudFrame frame)
    {
        if (active && context.SmartVisionOn && Character.Controlled is { } me)
        {
            hud.Plan(frame, me, words, detonators.Bombs, wanted);
        }
    }

    public void Draw(SpriteBatch sb, HudFrame frame)
    {
        if (active && context.SmartVisionOn && Character.Controlled is { } me)
        {
            hud.Draw(sb, frame, me, words, detonators.Bombs, wanted);
        }
    }

    private void Clear()
    {
        wanted.Clear();
        detonators.Bombs.Clear();
        context.Intel.Clear();
        active = false;
    }

    private void ScanWanted(Character me)
    {
        wanted.Clear();
        context.Intel.Marked.Clear();
        missions.Collect(me);
        foreach (MissionTarget target in missions.Targets)
        {
            string where = target.Subject is Item item ? WhereOf(item) : "";
            if (!titles.TryGetValue((target.Kind, target.Name), out string? title))
            {
                titles[(target.Kind, target.Name)] = title = words.Kind(target.Kind) + "  " + target.Name;
            }
            wanted.Add(new Wanted(target, where, title));
            context.Intel.Marked.Add((target.Anchor, target.Name, IntelHud.KindColor(target.Kind)));
        }
    }

    /// <summary>Where an item lies, in words, written once per holder and whether it is dead (a holder's name does not change within a round).</summary>
    private string WhereOf(Item item)
    {
        Entity? owner = item.ParentInventory?.Owner;
        if (owner is null)
        {
            return words.Floor;
        }
        var key = (owner, owner is Character { IsDead: true });
        if (wheres.TryGetValue(key, out string? known))
        {
            return known;
        }
        string where = owner switch
        {
            Character { IsDead: true } body => context.Texts.Format("intel.where.body", body.DisplayName),
            Character holder => context.Texts.Format("intel.where.with", holder.DisplayName),
            Item container => context.Texts.Format("intel.where.in", container.Name),
            _ => words.Floor,
        };
        wheres[key] = where;
        return where;
    }

    private void ScanRebels(Character me)
    {
        context.Intel.Suspects.Clear();
        foreach (Mission mission in GameMain.GameSession?.Missions ?? [])
        {
            foreach (Character character in MissionBindings.RebelsOf(mission))
            {
                if (character is { Removed: false, IsDead: false } && character != me)
                {
                    context.Intel.Suspects[character] = Suspicion.Rebel;
                }
            }
        }
    }
}
