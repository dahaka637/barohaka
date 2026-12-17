using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Core.Relations;
using Barohaka.Core.Vision;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.Features.Vision;

/// <summary>
/// The beings smart vision outlines: everyone in view but the player, walls or not, ten times a second; the living by
/// relation, the dead grey from the moment they die, fading as they cool (<see cref="VisionRules.Cold"/>); a body found
/// already dead is cold. Also how many hostiles are in view, for the visor's panel.
/// </summary>
internal sealed class Beings(ClientContext context)
{
    private const double Interval = 0.1;
    private const float ViewMargin = 600f;

    /// <summary>What is left of a cold body's outline.</summary>
    private const float ColdTrace = 0.12f;

    private readonly List<Character> list = [];
    private readonly HashSet<Character> seenAlive = [];
    private readonly Dictionary<Character, double> diedAt = [];
    private readonly List<Character> gone = [];
    private double foundAt = double.NegativeInfinity;

    public List<Character> List => list;

    public int HostilesInView { get; private set; }

    public void Update(Camera cam, double now)
    {
        if (now - foundAt < Interval)
        {
            return;
        }
        foundAt = now;
        list.Clear();
        HostilesInView = 0;
        Character? me = Character.Controlled;
        foreach (Character character in context.Frame.Characters)
        {
            if (character == me || character.Removed || !character.Enabled || character.Params.HideInThermalGoggles
                || !InView(cam, character.WorldPosition, ViewMargin))
            {
                continue;
            }
            list.Add(character);
            if (!character.IsDead)
            {
                seenAlive.Add(character);
                HostilesInView += context.Relations.Of(character).Relation == Relation.Hostile ? 1 : 0;
            }
            else if (!diedAt.ContainsKey(character))
            {
                // Seen alive before: it starts cooling now; found dead: already cold.
                diedAt[character] = seenAlive.Contains(character) ? now : now - VisionRules.CoolSeconds;
            }
        }
        if (seenAlive.Count + diedAt.Count > 512)
        {
            Prune();
        }
    }

    /// <summary>The outline's colour: the dead a grey dimming as they cool (alpha whole, so the inside is still erased), a rebel the visor knows of apart, else by relation.</summary>
    public Vector4 ColorOf(Character being, double now)
    {
        if (being.IsDead)
        {
            float cold = diedAt.TryGetValue(being, out double at) ? VisionRules.Cold((float)(now - at)) : 1f;
            return new Vector4(Theme.OutlineDead.ToVector3() * MathHelper.Lerp(1f, ColdTrace, cold), 1f);
        }
        if (context.Intel.Of(being) is not null)
        {
            return Theme.Suspect.ToVector4();
        }
        return (context.Relations.Of(being).Relation switch
        {
            Relation.Hostile => Theme.OutlineHostile,
            Relation.Neutral => Theme.OutlineNeutral,
            _ => Theme.OutlineAlly,
        }).ToVector4();
    }

    public void Clear()
    {
        list.Clear();
        seenAlive.Clear();
        diedAt.Clear();
        HostilesInView = 0;
        foundAt = double.NegativeInfinity;
    }

    /// <summary>True when a world point is within the camera's view, widened by <paramref name="margin"/>.</summary>
    public static bool InView(Camera cam, Vector2 at, float margin)
    {
        Rectangle view = cam.WorldView; // Y is its top edge, world Y up
        return at.X >= view.X - margin && at.X <= view.Right + margin && at.Y <= view.Y + margin && at.Y >= view.Y - view.Height - margin;
    }

    /// <summary>Forgets the removed (a long round leaves many).</summary>
    private void Prune()
    {
        seenAlive.RemoveWhere(static c => c.Removed);
        gone.Clear();
        foreach (Character body in diedAt.Keys)
        {
            if (body.Removed)
            {
                gone.Add(body);
            }
        }
        foreach (Character body in gone)
        {
            diedAt.Remove(body);
        }
    }
}
