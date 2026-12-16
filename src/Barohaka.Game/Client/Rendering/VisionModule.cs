using Barohaka.Aim;
using Barohaka.Core.Settings;
using Barohaka.Input;
using Barohaka.Runtime;
using Barohaka.Tactical;
using Barotrauma;
using Barotrauma.Lights;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Rendering;

/// <summary>
/// How the world is seen, everywhere (not only in the free camera): its key (F by default) turns smart vision on and off,
/// and in the special edition Ctrl+L cycles every mode (docs/adr/0015); turning smart vision on or off plays the tube's
/// power-up whine or its power-down.
/// <para>
/// Full light: the game's lighting is off, nothing is dark.
/// </para>
/// <para>
/// Smart vision, a modern image intensifier. The whole picture, not only the dark, goes through it:
/// <list type="bullet">
/// <item>the game's lighting stays, with its ambient light raised to a clear grey (applied right after the level sets its
/// own each frame, see <see cref="ApplyAmbient"/>) inside rooms as well as outside (the light map paints rooms with it
/// instead of black, still hiding the level's own light behind the hull, and the player is painted in it too, see
/// <see cref="PaintCharacters"/>), so nothing is black while what lamps and torches light still shows brighter;</item>
/// <item>what lies outside the line of sight is veiled far less and in black (the game's own veil, <c>LosAlpha</c>,
/// made opaque meanwhile), so the rooms behind a wall show dimly instead of black, and always darker than what is in
/// sight;</item>
/// <item>the finished frame then goes through the tube, before the game shows it through its own screen effects (see
/// <see cref="Tube"/>): turned mostly to its brightness, given the tube's noise where no lamp's light falls (even a
/// little light clears it; stronger the darker the player's surroundings), amplified and given a green phosphor's mint,
/// the same whatever colours the level or the submarine have; over it, a soft vignette;</item>
/// <item>every being in view is outlined along its real shape, a thin line along the edge of its own sprites with a soft
/// glow and no fill, over everything, walls included, as a target detector marks them: red for hostiles, sky blue
/// for neutrals, green for the own side; the dead turn grey at once, their outline fading as they cool. The silhouettes
/// are drawn with the game's solid-colour shader (the one its highlight and thermal goggles use) into an image of their
/// own before the world is drawn (<see cref="PrepareOutlines"/>, when switching render targets is safe), and their edge
/// is cut out there (the silhouette spread around, the silhouette itself erased);</item>
/// <item>hostiles also get brackets and their distance; hazards on screen a visor tag; eggs, minerals and toxin vents a
/// mark; a corner panel counts the hostiles in view and shows how exposed the player stands to lamp light.</item>
/// </list>
/// </para>
/// </summary>
internal sealed partial class VisionModule(ClientContext context) : Module, IUpdates, IDrawsHud
{
    /// <summary>
    /// The smart vision's ambient light: a dim, slightly cool grey, enough to make out all that is in sight (the dark in
    /// sight about as bright as the dark out of sight used to be) yet far below what a lamp adds, so what lamps and torches
    /// light shows some three times brighter (where to hide stays readable). Rooms get it too (the light map paints them
    /// with it instead of black, see ClientHooks.VisibleHullsPostfix).
    /// </summary>
    private static readonly Color SmartAmbient = new(76, 80, 84);

    /// <summary>
    /// How much of the out-of-sight veil is kept (the game's is 1). The veil is made opaque (black) meanwhile: the game
    /// colours the transparent one with the ambient light, which the smart vision raises, so what is out of sight came out
    /// brighter than what is in it. Black at this strength keeps it visible but always darker.
    /// </summary>
    private const float SmartLosAlpha = 0.2f;

    /// <summary>
    /// How much of the frame's colour the tube takes away (0 keeps it, 1 leaves brightness alone, as a real tube shows):
    /// a trace is kept, so a red alarm or a green lamp still reads as such.
    /// </summary>
    private const float Desaturation = 0.85f;

    /// <summary>The brightness of a colour, by the eye's sensitivity to each channel (the weights the game also uses).</summary>
    private static readonly Vector3 Luma = new(0.299f, 0.587f, 0.114f);

    /// <summary>
    /// The intensifier's gain added to every pixel's light (1 + this), the same on every channel: with the phosphor's
    /// tone it leaves the picture as bright as the eye saw the vision before the tube was green (about 1.15 times the
    /// frame).
    /// </summary>
    private static readonly Color Gain = new(79, 79, 79);

    /// <summary>The phosphor's mint (a modern green tube's, as photographs of one show it), multiplied in after the gain.</summary>
    private static readonly Color Tone = new(166, 255, 217);

    /// <summary>The outlines, by relation, as a target detector marks them; also the hostiles' brackets.</summary>
    private static readonly Color Hostile = new(255, 64, 56), Neutral = new(96, 184, 255), Ally = new(64, 255, 96);

    /// <summary>The visor's own readouts (its panel's title).</summary>
    private static readonly Color Readout = new(90, 220, 255);

    /// <summary>The dead: a cold grey from the moment they die, never mistaken for the living.</summary>
    private static readonly Color Dead = new(150, 154, 158);

    /// <summary>
    /// The tube's noise at its strongest (the player in the dark) and with the player in full light, where no lamp's light
    /// falls (see <see cref="Tube"/>).
    /// </summary>
    private const float NoiseInDark = 0.5f, NoiseInLight = 0.3f;

    /// <summary>
    /// How steeply light beyond the vision's own clears the noise: doubled this many times, so light half a unit above the
    /// slack clears it, a quarter halves it.
    /// </summary>
    private const int LightSteps = 1;

    /// <summary>Light this little above the vision's ambient (the dim spill that reaches the dark corners) does not clear the noise.</summary>
    private const float LightSlack = 0.1f;

    /// <summary>The outline's glow: each of the eight one-pixel copies of the edge around it, at this strength.</summary>
    private const float Glow = 0.2f;

    /// <summary>How long a body takes to cool, seconds: its grey outline and glow fading to a trace.</summary>
    private const float CoolSeconds = 90f;

    /// <summary>What is left of a cold body's outline.</summary>
    private const float ColdTrace = 0.12f;
    private static readonly Color Egg = new(255, 120, 205), Mineral = new(255, 214, 90), Toxin = new(186, 240, 70);
    private static readonly Color Shade = new(120, 170, 255), Dim = new(200, 205, 215), Lit = new(255, 200, 110);

    /// <summary>dst · (1 + src): every pixel brighter by the source's share.</summary>
    private static readonly BlendState GainBlend = new()
    {
        ColorSourceBlend = Blend.DestinationColor, ColorDestinationBlend = Blend.One, ColorBlendFunction = BlendFunction.Add,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One, AlphaBlendFunction = BlendFunction.Add,
    };

    /// <summary>src · k + dst · (1 − k): the frame's brightness laid over the frame itself.</summary>
    private static readonly BlendState MixBlend = new()
    {
        ColorSourceBlend = Blend.BlendFactor, ColorDestinationBlend = Blend.InverseBlendFactor, ColorBlendFunction = BlendFunction.Add,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One, AlphaBlendFunction = BlendFunction.Add,
        BlendFactor = new Color(Desaturation, Desaturation, Desaturation, Desaturation),
    };

    /// <summary>dst · src: the tone.</summary>
    private static readonly BlendState MultiplyBlend = new()
    {
        ColorSourceBlend = Blend.DestinationColor, ColorDestinationBlend = Blend.Zero, ColorBlendFunction = BlendFunction.Add,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One, AlphaBlendFunction = BlendFunction.Add,
    };

    /// <summary>dst + src, for premultiplied images (the silhouettes and their edge).</summary>
    private static readonly BlendState AddBlend = new()
    {
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One, ColorBlendFunction = BlendFunction.Add,
        AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.One, AlphaBlendFunction = BlendFunction.Add,
    };

    /// <summary>max(dst, src): the silhouettes spread without adding up (adding would wash their colour out to white).</summary>
    private static readonly BlendState MaxBlend = new()
    {
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One, ColorBlendFunction = BlendFunction.Max,
        AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.One, AlphaBlendFunction = BlendFunction.Max,
    };

    /// <summary>dst · (1 − src alpha): the silhouette erased from its spread copy, leaving its edge.</summary>
    private static readonly BlendState EraseBlend = new()
    {
        ColorSourceBlend = Blend.Zero, ColorDestinationBlend = Blend.InverseSourceAlpha, ColorBlendFunction = BlendFunction.Add,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.InverseSourceAlpha, AlphaBlendFunction = BlendFunction.Add,
    };

    /// <summary>dst − src: the vision's own ambient taken out of the light map, leaving the light lamps add.</summary>
    private static readonly BlendState LessBlend = new()
    {
        ColorSourceBlend = Blend.One, ColorDestinationBlend = Blend.One, ColorBlendFunction = BlendFunction.ReverseSubtract,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One, AlphaBlendFunction = BlendFunction.Add,
    };

    /// <summary>src · (1 − dst): with white, one minus the image (where it is lit becomes where the noise stays).</summary>
    private static readonly BlendState InvertBlend = new()
    {
        ColorSourceBlend = Blend.InverseDestinationColor, ColorDestinationBlend = Blend.Zero, ColorBlendFunction = BlendFunction.Add,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One, AlphaBlendFunction = BlendFunction.Add,
    };

    /// <summary>dst + src · (1 − dst): light added the less the brighter the picture already is (a screen blend).</summary>
    private static readonly BlendState ScreenBlend = new()
    {
        ColorSourceBlend = Blend.InverseDestinationColor, ColorDestinationBlend = Blend.One, ColorBlendFunction = BlendFunction.Add,
        AlphaSourceBlend = Blend.Zero, AlphaDestinationBlend = Blend.One, AlphaBlendFunction = BlendFunction.Add,
    };

    /// <summary>The outline's thickness in screen pixels at 1080 lines (thicker on taller screens), and the eight directions it is spread in.</summary>
    private const int Edge = 1;

    private static readonly Point[] Spread = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(-1, 1), new(1, -1), new(-1, -1)];

    /// <summary>Most points of interest marked at once.</summary>
    private const int MaxPoints = 64;

    /// <summary>Exposure below this is shadow, from it to <see cref="LitAbove"/> half light, above it exposed.</summary>
    private const float ShadowBelow = 0.15f, LitAbove = 0.45f;

    private enum PointKind : byte { Egg, Mineral, Toxin }

    private readonly record struct Point2(Item Item, PointKind Kind);

    /// <summary>The ambient light to force this frame, or null (read by the Level.DrawBack postfix).</summary>
    internal static Color? AmbientOverride { get; private set; }

    /// <summary>The running module, for the draw hooks (one client, one module).</summary>
    private static VisionModule? active;

    private bool applied, savedLighting = true;
    private float savedLosAlpha = 1f;
    private Binding? toggle;
#if SPECIAL
    private Binding? cycle;
#endif
    private SightMode beforeSmart = SightMode.Normal;
    private SightMode? lastMode;
    // The last living character the player had: the module can be off while there is none (the visor's gate closes with no
    // character), so a new life is told by the one before it being gone, not by having seen the gap.
    private Character? lastLiving;

    /// <summary>
    /// Drops the last living character once it is dead or removed, so the last round's is not held in memory; none counts
    /// as a new life just as a gone one does. A living one is kept: the visor taken off and put back is no new life.
    /// </summary>
    private void ForgetGoneCharacter()
    {
        if (lastLiving is { } character && (character.IsDead || character.Removed))
        {
            lastLiving = null;
        }
    }
    private Barotrauma.Sounds.Sound? powerOn, powerOff;
    private bool soundsTried;

    // A switch sound still being decoded when asked for, played once it is ready (dropped after PendingSeconds).
    private Barotrauma.Sounds.Sound? pending;
    private double pendingUntil;
    private const double PendingSeconds = 1;

    private readonly List<Character> beings = [];
    private readonly List<Point2> points = [];

    // The beings seen alive, and when a body was first seen dead (its cooling starts).
    private readonly HashSet<Character> alive = [];
    private readonly Dictionary<Character, double> diedAt = new();
    private double beingsAt = double.NegativeInfinity, pointsAt = double.NegativeInfinity;
    private int hostilesInView;
    private float exposure, shownExposure;
    private HazardKind? inside;

    private RenderTarget2D? silhouettes, edges, frameCopy, noise;
    private bool outlinesReady;
    // Where the outlines can be, on screen: the edge passes and their composition touch only this (not the whole screen).
    private Rectangle outlineArea;
    private Texture2D? vignette;
    private int textVersion = -1;
    private string title = "", hostilesFormat = "{0}", metres = "{0} m", lightWord = "", shadowWord = "", dimWord = "", litWord = "";
    private readonly Dictionary<HazardKind, (string Tag, string Alert)> hazardTexts = new();

    public override string Name => "vision";

    public override bool IsWanted(BarohakaSettings settings) => settings.General.Vision;

    protected internal override void OnEnable() => active = this;

    protected internal override void OnDisable()
    {
        Restore();
        ForgetGoneCharacter();
        if (active == this)
        {
            active = null;
        }
        // Full-screen images (tens of megabytes at high resolutions): made again the next time they are needed.
        silhouettes?.Dispose();
        edges?.Dispose();
        frameCopy?.Dispose();
        noise?.Dispose();
        vignette?.Dispose();
        silhouettes = edges = frameCopy = noise = null;
        vignette = null;
    }

    protected internal override void OnRoundChanged()
    {
        ForgetGoneCharacter();
        beings.Clear();
        points.Clear();
        alive.Clear();
        diedAt.Clear();
        hazardTags.Forget();
        pointNames.Forget();
        hostileDistances.Forget();
    }

    public void Update(float deltaTime)
    {
        LoadSounds();
        PlayPending();
        BarohakaSettings settings = context.Settings.Current;
        // Off whenever the player gets a living character again (a round starts, a respawn): on by choice only, quietly.
        // Switching to another living crew member is not a new life.
        Character? controlled = Character.Controlled;
        bool living = controlled is { IsDead: false, Removed: false };
        bool newLife = living && controlled != lastLiving && (lastLiving is null || lastLiving.IsDead || lastLiving.Removed);
        if (newLife && settings.Camera.Sight == SightMode.NightVision)
        {
            SightMode back = beforeSmart == SightMode.NightVision ? SightMode.Normal : beforeSmart;
            context.Settings.Update(s => s.Camera.Sight = back);
            settings = context.Settings.Current;
            lastMode = back;
        }
        if (living)
        {
            lastLiving = controlled;
        }
        toggle = Binding.Track(toggle, settings.Camera.SightBinding);
        bool inGame = Screen.Selected == GameMain.GameScreen && Character.Controlled is not null;
        // Both read every tick (each keeps its own edge); with Ctrl+L and F, a press reaches only its own chord.
        bool togglePressed = toggle!.Pressed();
#if SPECIAL
        cycle = Binding.Track(cycle, settings.Camera.CycleBinding);
        bool cyclePressed = cycle!.Pressed();
#else
        // Two sight modes in the public edition (docs/adr/0015): F alone switches.
        bool cyclePressed = false;
#endif
        if (inGame && cyclePressed && !InputGuard.Blocked)
        {
            context.Settings.Update(s => s.Camera.Sight = (SightMode)(((int)s.Camera.Sight + 1) % 3));
            settings = context.Settings.Current;
        }
        else if (inGame && togglePressed && !InputGuard.Blocked)
        {
            // Smart vision on, or back to what was on before it.
            SightMode current = settings.Camera.Sight;
            if (current != SightMode.NightVision)
            {
                beforeSmart = current;
            }
            SightMode next = current == SightMode.NightVision ? beforeSmart : SightMode.NightVision;
            context.Settings.Update(s => s.Camera.Sight = next);
            settings = context.Settings.Current;
        }
        SightMode mode = settings.Camera.Sight;
        if (lastMode is { } previous && previous != mode && inGame && (mode == SightMode.NightVision || previous == SightMode.NightVision))
        {
            PlaySwitch(mode == SightMode.NightVision);
        }
        lastMode = mode;
        if (mode == SightMode.Normal || Screen.Selected != GameMain.GameScreen)
        {
            Restore();
            return;
        }
        if (!applied)
        {
            savedLighting = GameMain.LightManager.LightingEnabled;
            savedLosAlpha = GameMain.LightManager.LosAlpha;
            applied = true;
        }
        // The game sets these back by itself (level start, character changes, camera transitions): held every tick.
        bool smart = mode == SightMode.NightVision;
        GameMain.LightManager.LightingEnabled = smart;
        GameMain.LightManager.LosAlpha = smart ? SmartLosAlpha : savedLosAlpha;
        GameMain.LightManager.LosMode = smart ? LosMode.Opaque : GameSettings.CurrentConfig.Graphics.LosMode;
        AmbientOverride = smart ? SmartAmbient : null;
        if (!smart)
        {
            beings.Clear();
            return;
        }
        double now = Timing.TotalTime;
        Character? me = Character.Controlled;
        if (now - beingsAt >= 0.1)
        {
            beingsAt = now;
            FindBeings();
        }
        if (now - pointsAt >= 0.25)
        {
            pointsAt = now;
            FindPoints();
            if (me is not null)
            {
                // The caves' harmful zones come from the shared scene (throttled there).
                context.Scene.Refresh(me, context.SceneFocus, now);
                exposure = Exposure(me);
                inside = InsideHazard(me);
            }
        }
        shownExposure += (exposure - shownExposure) * MathF.Min(1f, deltaTime * 6f);
    }

    /// <summary>The game's own lighting back, the vision's picture dropped (off, normal sight, or paused by its breaker).</summary>
    internal void Restore()
    {
        AmbientOverride = null;
        beings.Clear();
        points.Clear();
        inside = null;
        outlinesReady = false;
        if (applied)
        {
            GameMain.LightManager.LightingEnabled = savedLighting;
            GameMain.LightManager.LosAlpha = savedLosAlpha;
            // The line of sight's look as the player set it in the game's graphics settings.
            GameMain.LightManager.LosMode = GameSettings.CurrentConfig.Graphics.LosMode;
            applied = false;
        }
    }

    /// <summary>
    /// The tube's power-up whine or its power-down click, in the game's interface sound category (its volume setting
    /// applies). The sounds are original, synthesised by tools/sounds, embedded in the module and written next to the
    /// settings the first time, because the game loads sounds from files.
    /// </summary>
    private void PlaySwitch(bool on)
    {
        LoadSounds();
        Barotrauma.Sounds.Sound? sound = on ? powerOn : powerOff;
        pending = null;
        if (sound is { Loading: true })
        {
            pending = sound;
            pendingUntil = Timing.TotalTime + PendingSeconds;
            return;
        }
        sound?.Play(0.6f, Barotrauma.Sounds.SoundManager.SoundCategoryUi);
    }

    /// <summary>
    /// Loads the switch sounds once, ahead of the first switch: the game decodes an ogg in the background
    /// (<c>OggSound</c>, <c>Loading</c>) and a sound played meanwhile is silent, so loaded on the first switch the first
    /// whine was never heard.
    /// </summary>
    private void LoadSounds()
    {
        if (soundsTried || GameMain.SoundManager is not { Disabled: false })
        {
            return;
        }
        soundsTried = true;
        try
        {
            powerOn = LoadSound("nightvision_on");
            powerOff = LoadSound("nightvision_off");
        }
        catch (IOException)
        {
            // No writable folder for the files: the switch stays silent.
        }
    }

    /// <summary>Plays a switch sound asked for while it was still decoding, as soon as it is ready.</summary>
    private void PlayPending()
    {
        if (pending is null)
        {
            return;
        }
        if (Timing.TotalTime > pendingUntil)
        {
            pending = null;
        }
        else if (!pending.Loading)
        {
            pending.Play(0.6f, Barotrauma.Sounds.SoundManager.SoundCategoryUi);
            pending = null;
        }
    }

    private Barotrauma.Sounds.Sound? LoadSound(string name)
    {
        if (GameMain.SoundManager is not { Disabled: false } sounds)
        {
            return null;
        }
        using Stream? embedded = typeof(VisionModule).Assembly.GetManifestResourceStream($"sound.{name}.ogg");
        if (embedded is null)
        {
            return null;
        }
        string folder = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(context.Settings.Path)!, "sounds");
        Directory.CreateDirectory(folder);
        string path = System.IO.Path.Combine(folder, name + ".ogg");
        using (var file = new FileStream(path, FileMode.Create, FileAccess.Write))
        {
            embedded.CopyTo(file);
        }
        return sounds.LoadSound(path);
    }

    /// <summary>True when a world point is within the camera's view, widened by <paramref name="margin"/>.</summary>
    private static bool InView(Camera cam, Vector2 at, float margin)
    {
        Rectangle view = cam.WorldView; // Y is its top edge, world Y up
        return at.X >= view.X - margin && at.X <= view.Right + margin && at.Y <= view.Y + margin && at.Y >= view.Y - view.Height - margin;
    }

    /// <summary>The beings in view, walls or not, ten times a second: the living, and the dead (outlined in grey).</summary>
    private void FindBeings()
    {
        beings.Clear();
        hostilesInView = 0;
        Character? me = Character.Controlled;
        Camera cam = GameMain.GameScreen.Cam;
        foreach (Character character in Character.CharacterList)
        {
            if (character == me || character.Removed || !character.Enabled || character.Params.HideInThermalGoggles
                || !InView(cam, character.WorldPosition, 600f))
            {
                continue;
            }
            beings.Add(character);
            if (!character.IsDead)
            {
                alive.Add(character);
                hostilesInView += me is not null && context.Hostility.Of(me, character) == Relation.Hostile ? 1 : 0;
            }
            else if (!diedAt.ContainsKey(character))
            {
                // Seen alive before: it starts cooling now; found dead: already cold.
                diedAt[character] = alive.Contains(character) ? Timing.TotalTime : Timing.TotalTime - CoolSeconds;
            }
        }
        if (alive.Count + diedAt.Count > 512)
        {
            // Forget the removed (a long round leaves many).
            alive.RemoveWhere(c => c.Removed);
            foreach (Character gone in diedAt.Keys.Where(c => c.Removed).ToList())
            {
                diedAt.Remove(gone);
            }
        }
    }

    /// <summary>
    /// How far a body has cooled, 0 (just died) to 1 (cold, by <see cref="CoolSeconds"/>), fast at first as a body loses its
    /// heat: its grey glow fades to a trace meanwhile, and its dark in the light map brightens to the vision's light (see
    /// <see cref="PaintCharacters"/>), so a cold body looks as anything else in sight.
    /// </summary>
    private float Cold(Character body)
    {
        float t = diedAt.TryGetValue(body, out double at) ? Math.Clamp((float)(Timing.TotalTime - at) / CoolSeconds, 0f, 1f) : 1f;
        return 1f - (1f - t) * (1f - t);
    }

    private static readonly Identifier OreTag = "ore".ToIdentifier(), ToxinTag = "toxinsvent".ToIdentifier();

    /// <summary>Eggs, minerals and toxin vents lying in the world (not carried or stored), in view, four times a second.</summary>
    private void FindPoints()
    {
        points.Clear();
        Camera cam = GameMain.GameScreen.Cam;
        foreach (Item item in Item.ItemList)
        {
            if (points.Count == MaxPoints)
            {
                break;
            }
            if (item.Removed || item.ParentInventory is not null || item.HiddenInGame || !InView(cam, item.WorldPosition, 200f))
            {
                continue;
            }
            if (item.HasTag(ToxinTag))
            {
                points.Add(new Point2(item, PointKind.Toxin));
            }
            else if (item.HasTag(OreTag))
            {
                points.Add(new Point2(item, PointKind.Mineral));
            }
            else if (item.Prefab.Identifier.Value.Contains("egg", StringComparison.OrdinalIgnoreCase))
            {
                points.Add(new Point2(item, PointKind.Egg));
            }
        }
    }

    /// <summary>
    /// How much lamp light reaches the player, 0 (dark) to 1 (fully lit): every lamp within its range adds its brightness
    /// (colour, alpha, current flicker) fading linearly to its edge, unless a wall stands between (rock and hulls alike);
    /// outside, a lamp inside a hull does not count. Lamps are not aimed here: a spotlight counts all round (an estimate
    /// that errs toward caution).
    /// </summary>
    private static float Exposure(Character me)
    {
        Vector2 at = me.WorldPosition;
        Submarine? frame = me.Submarine;
        float sum = 0f;
        foreach (LightSource light in GameMain.LightManager.Lights)
        {
            if (!light.Enabled || light.IsBackground || light.Range < 1f || light.CurrentBrightness <= 0.01f)
            {
                continue;
            }
            Vector2 lamp = light.WorldPosition;
            float distance = Vector2.Distance(lamp, at);
            if (distance >= light.Range)
            {
                continue;
            }
            Color color = light.Color;
            float value = (1f - distance / light.Range) * (0.3f * color.R + 0.59f * color.G + 0.11f * color.B) / 255f * (color.A / 255f) * light.CurrentBrightness;
            if (value < 0.02f)
            {
                continue;
            }
            // Outside, a lamp inside a hull does not light the water. Walls between: cast from the player along the
            // world offset, in the player's own physics space (the game's own sight test does the same).
            if (frame is null && light.ParentSub is not null && Hull.FindHull(lamp) is not null
                || Submarine.CheckVisibility(me.SimPosition, me.SimPosition + (lamp - at) / 100f) is not null)
            {
                continue;
            }
            sum += value;
            if (sum >= 1f)
            {
                return 1f;
            }
        }
        return sum;
    }

    /// <summary>The kind of harmful zone the player stands in, if any.</summary>
    private HazardKind? InsideHazard(Character me)
    {
        foreach (HazardZone zone in context.Scene.Hazards)
        {
            if (zone.Damaging && zone.Kind != HazardKind.Current && Vector2.DistanceSquared(zone.Position, me.WorldPosition) <= zone.Radius * zone.Radius)
            {
                return zone.Kind;
            }
        }
        return null;
    }

    /// <summary>The outline's colour: the dead grey, a rebel or traitor the visor knows of apart, else by relation.</summary>
    private Color RelationColor(Character me, Character other) => other.IsDead ? Dead
        : context.Briefing.Of(other) is not null ? Intel.IntelModule.SuspectColor
        : context.Hostility.Of(me, other) switch
    {
        Relation.Hostile => Hostile,
        Relation.Neutral => Neutral,
        _ => Ally,
    };

}
