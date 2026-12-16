using Barohaka.Core.Settings;
using Barohaka.Input;
using Barohaka.Localization;
using Barohaka.Runtime;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace Barohaka.Visor;

/// <summary>
/// The Barohaka headset (docs/adr/0014): whether the vision needs it and whether the player wears it, which the runtime
/// turns into the host's gate every tick. While it is required and not worn, the vision's key says what is missing.
/// </summary>
internal sealed class VisorModule(ClientContext context) : Module, IGuiLayer
{
    /// <summary>The item's identifier, in content/visor/barohaka.xml.</summary>
    public static readonly Identifier Item = EnhancedVision.VisorItem;

    private static readonly Color Tint = new(140, 230, 190);

    private Binding? key;

    public override string Name => "visor";

    public override bool IsWanted(BarohakaSettings settings) => Required;

    /// <summary>
    /// True when the vision needs the headset: always in the public edition (docs/adr/0015), once the game loaded the item
    /// (a game without it never locks the vision away). The special edition has no headset.
    /// </summary>
    public static bool Required => !Edition.Special && ItemPrefab.Prefabs.ContainsKey(Item);

    /// <summary>True when <paramref name="character"/> wears an unbroken Barohaka in an equipped slot (not just carried).</summary>
    public static bool Worn(Character? character) => character?.HasEquippedItem(Item, allowBroken: false) == true;

    public void AddToGuiUpdateList()
    {
        key = Binding.Track(key, context.Settings.Current.Camera.ToggleBinding);
        // Only with a living character of one's own: dead or spectating, there is nothing to equip.
        if (key.Pressed() && !context.VisionAllowed && Character.Controlled is { IsDead: false } && Screen.Selected == GameMain.GameScreen && !GUI.PauseMenuOpen
            && !GUI.SettingsMenuOpen && !InputGuard.Blocked)
        {
            GUI.AddMessage(Texts.Get("visor.needed"), Tint);
        }
    }
}
