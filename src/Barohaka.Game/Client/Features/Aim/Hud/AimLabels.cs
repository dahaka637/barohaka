using Barohaka.Client.Platform;
using Barohaka.Core.Layout;
using Microsoft.Xna.Framework;
using NumVector2 = System.Numerics.Vector2;

namespace Barohaka.Client.Features.Aim.Hud;

/// <summary>
/// The aim's movable texts as labels of the HUD's layout (each kind its own id over the entity's, <see cref="HudLayout.LabelId"/>):
/// asked for in the plan, drawn where the layout put them, so they keep off the readouts and each other.
/// </summary>
internal static class AimLabels
{
    public const int Distance = 1, Chance = 2, GhostTime = 3, EdgeDistance = 4, AreaCount = 5, Danger = 6, Readiness = 7, Toast = 8, EdgeCount = 9;

    /// <summary>How much each matters: the higher is laid out first.</summary>
    private static int Priority(int kind) => kind switch
    {
        Readiness => 90,
        Toast => 80,
        Danger => 70,
        AreaCount => 60,
        Chance => 50,
        GhostTime => 40,
        EdgeDistance => 30,
        EdgeCount => 25,
        _ => 0,
    };

    /// <summary>Asks for a label of <paramref name="size"/> meeting <paramref name="anchor"/>, <paramref name="gap"/> over it (under when <paramref name="below"/>).</summary>
    public static void Ask(HudFrame hud, int kind, int entity, Vector2 anchor, Vector2 size, float gap, bool below)
    {
        int id = HudLayout.LabelId(kind, entity);
        hud.Layout.Request(id, id, new NumVector2(anchor.X, anchor.Y), new NumVector2(size.X, size.Y), gap, below, Priority(kind));
    }

    /// <summary>Where the layout put the label (its top left); false when there was no room and it is not shown.</summary>
    public static bool Where(HudFrame hud, int kind, int entity, out Vector2 min)
    {
        bool laid = hud.Layout.TryGet(HudLayout.LabelId(kind, entity), out LaidLabel label) && label.Head;
        min = new Vector2(label.Min.X, label.Min.Y);
        return laid;
    }
}
