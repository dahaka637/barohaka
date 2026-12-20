using Barohaka.Client.Platform.Bindings;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Client.Features.Aim.Hud;

/// <summary>
/// With smart vision on, a dark outline under the game's hand weapon crosshair: its white sight and pointer over the
/// tube's bright mint are hard to see. The game's sprites stamped dark around where it draws them, in the HUD pass that
/// runs just before the game draws the crosshair, so the game's shape and colour stay on top, readable on any
/// background. Drawn only when the game draws it (RangedWeapon.DrawHUD's own conditions), faint with the sight while it
/// reloads.
/// </summary>
internal static class CrosshairOutline
{
    /// <summary>How dark the outline is, and how far it reaches past the sprite's edge, pixels at UI scale 1.</summary>
    private const float Alpha = 0.75f, Reach = 1.5f;

    private static readonly Vector2[] Around =
        [new(1f, 0f), new(-1f, 0f), new(0f, 1f), new(0f, -1f), new(0.71f, 0.71f), new(-0.71f, 0.71f), new(0.71f, -0.71f), new(-0.71f, -0.71f)];

    public static void Draw(SpriteBatch sb, Character me, float scale)
    {
        if (!me.IsKeyDown(InputType.Aim) || !me.CanAim || me.ViewTarget is Item { Prefab.FocusOnSelected: true } || me.AnimController.IsHoldingToRope
            || GUI.MouseOn != null || Inventory.IsMouseOnInventory || GameMain.Instance.Paused || CharacterHUD.HideHUD || CharacterHUD.IsCampaignInterfaceOpen)
        {
            return;
        }
        float reach = MathF.Max(1f, Reach * scale);
        foreach (Item held in me.HeldItems)
        {
            // Each weapon in hand draws its own crosshair (two pistols, two).
            if (held.GetComponent<RangedWeapon>() is not { DrawHudWhenEquipped: true } weapon || CrosshairBindings.Of(weapon) is not { } crosshair)
            {
                continue;
            }
            if (crosshair.SightShown && crosshair.Sight is { } sight)
            {
                Stamp(sb, sight, crosshair.SightAt, crosshair.SightScale, reach, weapon.ReloadTimer <= 0f ? 1f : 0.2f);
            }
            if (crosshair.Pointer is { } pointer)
            {
                Stamp(sb, pointer, crosshair.PointerAt, crosshair.PointerScale, reach, 1f);
            }
        }
    }

    private static void Stamp(SpriteBatch sb, Sprite sprite, Vector2 at, float size, float reach, float alpha)
    {
        Color shade = Color.Black * (Alpha * alpha);
        foreach (Vector2 direction in Around)
        {
            sprite.Draw(sb, at + direction * reach, shade, 0f, size);
        }
    }
}
