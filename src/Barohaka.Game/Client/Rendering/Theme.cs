using Microsoft.Xna.Framework;

namespace Barohaka.Rendering;

/// <summary>
/// The visual language (docs/04-visual-language.md): a warm bone ink for neutral information and one saturated colour per
/// meaning. Colours are faded with <c>colour * alpha</c>, which in the game's colour type scales the alpha alone: what its
/// non-premultiplied sprite batches (the HUD's) expect. A batch that adds light (one-to-one blending) ignores the alpha,
/// so there every channel must be scaled.
/// </summary>
internal static class Theme
{
    /// <summary>Neutral marks and text.</summary>
    public static readonly Color Ink = new(233, 228, 214);

    /// <summary>Hostile contacts: a plain red, apart from every warm colour of the lock, grenades and hazards.</summary>
    public static readonly Color Hostile = new(255, 59, 48);

    /// <summary>The locked target and everything about the lock.</summary>
    public static readonly Color Lock = new(255, 184, 28);

    /// <summary>The player's own position on the maps: a cyan apart from every contact colour.</summary>
    public static readonly Color Self = new(102, 220, 226);

    /// <summary>Own crew and allies.</summary>
    public static readonly Color Friendly = new(89, 214, 164);

    /// <summary>Neutral contacts (traders, encounter submarines, wrecks, outposts): a blue, never mistaken for the hostile red.</summary>
    public static readonly Color Neutral = new(96, 176, 255);

    /// <summary>The terrain's lines on the maps and the trails of rounds fired by neither side.</summary>
    public static readonly Color Steel = new(143, 161, 174);

    /// <summary>The smart vision's aiming laser, an infrared beam as the tube shows it: a blue-green, and gold while the aimlock follows a target.</summary>
    public static readonly Color Laser = new(40, 235, 195), LaserLocked = new(255, 204, 64);

    /// <summary>Grenades: an armed one's warning and a throw's predicted path; a yellow apart from the lock's amber.</summary>
    public static readonly Color Grenade = new(255, 226, 64);

    /// <summary>Terrain fills: rock blue grey, sea floor ochre, ice light blue, islands lilac grey.</summary>
    public static readonly Color Rock = new(58, 74, 92), SeaFloor = new(112, 90, 52), Ice = new(120, 176, 210), Island = new(104, 96, 124);

    /// <summary>Wrecks: a dull red hull, quieter than a hostile ship.</summary>
    public static readonly Color Wreck = new(168, 76, 66);

    /// <summary>Water inside rooms, as the status monitor shows it.</summary>
    public static readonly Color Water = new(52, 128, 230);

    /// <summary>Water currents: a muted sea blue, quieter than every contact colour.</summary>
    public static readonly Color Current = new(92, 158, 196);

    /// <summary>Webs that hold a hull: a pale beige.</summary>
    public static readonly Color Web = new(214, 196, 158);

    /// <summary>Hydrothermal vents and lava: hot orange.</summary>
    public static readonly Color Vent = new(255, 138, 40);

    /// <summary>Spores and contamination: purple.</summary>
    public static readonly Color Spores = new(176, 92, 255);

    /// <summary>The caves' gas that drains a diving suit's oxygen: a pale toxic teal.</summary>
    public static readonly Color Gas = new(110, 226, 196);

    /// <summary>Environmental hazards.</summary>
    public static readonly Color Hazard = new(215, 242, 90);

    /// <summary>Underlay that keeps thin marks readable on bright scenes.</summary>
    public static readonly Color Shadow = new(0, 0, 0);

    /// <summary>Opacity of the shadow underlay.</summary>
    public const float ShadowAlpha = 0.55f;

    /// <summary>Base stroke width at 1080p, before UI scale.</summary>
    public const float Stroke = 1.6f;
}
