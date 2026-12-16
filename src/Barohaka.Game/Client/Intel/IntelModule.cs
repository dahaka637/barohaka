using FieldInfo = System.Reflection.FieldInfo;
using MemberInfo = System.Reflection.MemberInfo;
#if SPECIAL
using Barohaka.Core.Intel;
#endif
using Barohaka.Core.Geometry;
using Barohaka.Core.Settings;
using Barohaka.Localization;
using Barohaka.Rendering;
using Barohaka.Runtime;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Intel;

/// <summary>
/// The visor's intelligence, while smart vision is on:
/// <list type="bullet">
/// <item>Armed detonators: the time left (their battery is the timer: it drains a unit a second, and at zero the
/// detonator sets off what it holds), what they hold and how far its blast reaches, as a ring on the world; off screen,
/// an arrow at the edge with the time.</item>
/// <item>Every mission target, exactly where it is (<see cref="MissionTargets"/>): items to fetch, minerals to collect,
/// things to destroy, creatures and people to kill, hostages to rescue, spots to scan, the beacon's devices to get
/// working, and scripted objectives' items. A pin (a crosshair on a body) in the kind's colour with its word, the name,
/// where an item lies (on the floor, in a container, on someone) and the distance; off screen, arrows for the nearest
/// few; on the tactical map, a mark in the same colour. What the player carries is not shown.</item>
/// <item>Who will turn: the passengers or prisoners an escort mission set to rebel (the server tells every client), and
/// the round's traitors when the settings ask for them (off by default; the server only tells its owner, or a player
/// granted <c>f3intel</c>; needs Barohaka on the server). Their outline takes its own colour (<see cref="Briefing"/>) and a tag over the head says why.</item>
/// </list>
/// Scanned a few times per second; drawing reuses the snapshot.
/// </summary>
internal sealed class IntelModule(ClientContext context) : Module, IUpdates, IDrawsHud
{
    private const double ScanSeconds = 0.25;

    /// <summary>A detonator's battery past this is no timer (a plain one starts at the float's maximum until armed).</summary>
    private const float MaxTimerSeconds = 3600f;

#if SPECIAL
    /// <summary>Most of the server's lines kept until the module reads them.</summary>
    private const int InboxLimit = 32;

    /// <summary>
    /// The server's lines about traitors as they reach the console (DebugConsole.NewMessage, on any thread), with the level
    /// they arrived in: a line is only ever this round's word, even when a campaign plays the same level again. Traitor
    /// intel is the special edition's (docs/adr/0015).
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentQueue<(string Line, Level? Level)> Inbox = new();
#endif

    /// <summary>Rebels and traitors stand out in this colour: neither friend nor plain enemy.</summary>
    internal static readonly Color SuspectColor = new(255, 70, 210);

    private static readonly Color BombColor = new(255, 60, 40);

    // The game keeps the escort mission internal: found by name.
    private static readonly Type? EscortMission = AccessTools.TypeByName("Barotrauma.EscortMission");
    private static readonly FieldInfo? Terrorists = EscortMission is null ? null : AccessTools.Field(EscortMission, "terroristCharacters");

    private static readonly FieldInfo? EncounterBehavior = AccessTools.Field(typeof(SubmarineEncounterMission), "sonarMarkerBehavior");
    private static readonly FieldInfo? EncounterInRange = AccessTools.Field(typeof(SubmarineEncounterMission), "inSonarRange");
    private static readonly FieldInfo? EncounterHidden = AccessTools.Field(typeof(SubmarineEncounterMission), "subCurrentlyHidden");

    // The encounter's private SonarBehavior.Approximate, boxed once (the getter runs every frame the sonar draws).
    private static readonly object? Approximate = EncounterBehavior?.FieldType is { IsEnum: true } behavior && Enum.TryParse(behavior, "Approximate", out object? value) ? value : null;

    /// <summary>The game members bound by reflection; the game tests check them.</summary>
    internal static IEnumerable<(string Name, MemberInfo? Member)> Targets()
    {
        yield return ("EscortMission.terroristCharacters", Terrorists);
        yield return ("SubmarineEncounterMission.sonarMarkerBehavior", EncounterBehavior);
        yield return ("SubmarineEncounterMission.inSonarRange", EncounterInRange);
        yield return ("SubmarineEncounterMission.subCurrentlyHidden", EncounterHidden);
    }

#if SPECIAL
    /// <summary>DebugConsole.NewMessage postfix: keeps the server's traitor lines for the module (see <see cref="Inbox"/>).</summary>
    internal static void Heard(string? line)
    {
        if (line is not null && line.StartsWith(IntelProtocol.ReplyPrefix, StringComparison.Ordinal) && Inbox.Count < InboxLimit)
        {
            Inbox.Enqueue((line, Level.Loaded));
        }
    }
#endif

    /// <summary>
    /// SubmarineEncounterMission.SonarLabels postfix. Out of sonar range, a pirate-like encounter marks its submarine only
    /// roughly: where it patrols, or where it was last seen. With Barohaka's sonar, which shows submarines as they are,
    /// those guesses give way to one mark where the submarine really is; every other mark stays as the game makes it.
    /// </summary>
    internal static void ReplaceGuesses(SubmarineEncounterMission mission, ref IEnumerable<(LocalizedString Label, Vector2 Position)> labels, BarohakaSettings settings)
    {
        if (!settings.General.Vision || !settings.Sonar.Enhanced || mission.EncounterType == EncounterType.Transport
            || Approximate is null || !Approximate.Equals(EncounterBehavior?.GetValue(mission)) || EncounterInRange?.GetValue(mission) is true
            || EncounterHidden?.GetValue(mission) is true
            || mission.MissionSub is not { Removed: false } sub || !labels.Any())
        {
            return;
        }
        labels = [(mission.Prefab.SonarLabel, sub.WorldPosition)];
    }

    private readonly record struct Bomb(Item Item, float? Seconds, float Reach, string Contents);

    /// <summary>
    /// A mission target and where it lies, in words (for an item: on the floor, in a container, on someone). Targets whose
    /// labels say the same share a <c>Key</c>; those whose off-screen arrows do (the kind and the name) share <c>Named</c>.
    /// </summary>
    private readonly record struct Wanted(MissionTarget Target, string Where, string Title, int Key, int Named);

    /// <summary>Most off-screen arrows at once (the nearest targets, those lying the same way as one): a mining mission alone has a dozen minerals.</summary>
    private const int MaxArrows = 6;

    private readonly List<Bomb> bombs = [];
    private readonly List<Wanted> wanted = [];
    private readonly List<MissionTarget> targets = [];
    private readonly Dictionary<string, int> keys = new(StringComparer.Ordinal);
    private readonly Dictionary<TargetKind, string> kindWords = [];

    // The visor's labels on the world, laid out with the other kinds' (docs/04-visual-language.md §5); each label's or
    // arrow's target this frame, in the order they were added.
    private readonly Callouts wantedLabels = new(context.Labels, below: false), arrowLabels = new(context.Labels, below: false),
        suspectTags = new(context.Labels, below: false), bombTimes = new(context.Labels, below: false), bombContents = new(context.Labels, below: true);
    private readonly List<int> labelled = [], pointed = [];
    private readonly List<(Vector2 Tip, Vector2 Direction)> arrows = [];
    private readonly List<Suspicion> tagged = [];
    private readonly Dictionary<ItemPrefab, bool> detonators = [];
    private readonly Dictionary<ItemPrefab, float> blasts = [];
#if SPECIAL
    // Resolved to characters as the line arrives: ids are handed out again once a body is gone.
    private readonly HashSet<Character> traitors = [];
    private string round = "", askedRound = "";
#endif
    private double nextScan;
    private bool active;

    private int textVersion = -1;
    private string seconds = "{0} s", armed = "", empty = "", rebel = "", traitor = "", metres = "{0} m";

    public override string Name => "intel";

    public override bool IsWanted(BarohakaSettings settings) => settings.General.Vision;

    // Switched off, the module hears no round change: what it knew of the round goes with it.
    protected internal override void OnDisable()
    {
        Clear();
#if SPECIAL
        traitors.Clear();
        askedRound = "";
#endif
    }

    protected internal override void OnRoundChanged()
    {
        Clear();
#if SPECIAL
        traitors.Clear();
        askedRound = "";
#endif
        detonators.Clear();
        blasts.Clear();
        detonatorItems.Clear();
        detonatorsAt = double.NegativeInfinity;
        wantedLabels.Forget();
        arrowLabels.Forget();
        suspectTags.Forget();
    }

    private void Clear()
    {
        bombs.Clear();
        wanted.Clear();
        context.Briefing.Suspects.Clear();
        context.Scene.MarkedItems.Clear();
        active = false;
    }

    public void Update(float deltaTime)
    {
        double now = Timing.TotalTime;
        if (now < nextScan)
        {
            return;
        }
        nextScan = now + ScanSeconds;
#if SPECIAL
        // The server's word is read whether the visor is on or not, so a line is never missed.
        ReadServer();
#endif
        Character? me = Character.Controlled;
        if (me is null || context.Settings.Current.Camera.Sight != SightMode.NightVision || Screen.Selected != GameMain.GameScreen)
        {
            if (active)
            {
                Clear();
            }
            return;
        }
        active = true;
        RefreshTexts();
        ScanBombs();
        ScanWanted(me);
#if SPECIAL
        round = IntelProtocol.RoundKey(Level.Loaded?.Seed);
        AskServer();
#endif
        ScanSuspects(me);
    }

    private void RefreshTexts()
    {
        if (textVersion == Texts.Localizer.Version)
        {
            return;
        }
        textVersion = Texts.Localizer.Version;
        seconds = Texts.Get("intel.bomb.seconds");
        armed = Texts.Get("intel.bomb");
        empty = Texts.Get("intel.bomb.empty");
        rebel = Texts.Get("intel.rebel");
        foreach (TargetKind kind in Enum.GetValues<TargetKind>())
        {
            kindWords[kind] = Texts.Get("intel.kind." + kind.ToString().ToLowerInvariant());
        }
        traitor = Texts.Get("intel.traitor");
        metres = Texts.Get("unit.meters");
    }

    // Detonators, taken from the whole level once a second; the scan walks only these.
    private readonly List<Item> detonatorItems = [];
    private double detonatorsAt = double.NegativeInfinity;

    /// <summary>Armed detonators: a lit light (the game's sign it is armed and counting), their battery the time left.</summary>
    private void ScanBombs()
    {
        bombs.Clear();
        if (Timing.TotalTime - detonatorsAt >= 1.0)
        {
            detonatorsAt = Timing.TotalTime;
            detonatorItems.Clear();
            foreach (Item item in Item.ItemList)
            {
                if (!item.Removed && IsDetonator(item.Prefab))
                {
                    detonatorItems.Add(item);
                }
            }
        }
        foreach (Item item in detonatorItems)
        {
            if (item.Removed || item.GetComponent<LightComponent>() is not { IsOn: true })
            {
                continue;
            }
            float? left = item.GetComponent<PowerContainer>() is { } battery && battery.Charge < MaxTimerSeconds ? MathF.Max(battery.Charge, 0f) : null;
            float reach = 0f;
            var names = new Dictionary<string, int>();
            foreach (Item inside in item.ContainedItems)
            {
                float blast = Blast(inside.Prefab);
                if (blast <= 0f)
                {
                    continue;
                }
                reach = MathF.Max(reach, blast * (1f + inside.GetQualityModifier(Quality.StatType.ExplosionRadius)));
                names[inside.Name] = names.GetValueOrDefault(inside.Name) + 1;
            }
            string contents = names.Count == 0 ? empty : string.Join(", ", names.Select(n => n.Value > 1 ? $"{n.Key} ×{n.Value}" : n.Key));
            bombs.Add(new Bomb(item, left, reach, contents));
        }
    }

    /// <summary>A detonator by its tag or name, with the parts a timer needs (something to hold, a light, a battery).</summary>
    private bool IsDetonator(ItemPrefab prefab)
    {
        if (!detonators.TryGetValue(prefab, out bool yes))
        {
            yes = (prefab.Tags.Contains("detonator".ToIdentifier()) || prefab.Identifier.Value.Contains("detonator", StringComparison.OrdinalIgnoreCase))
                && prefab.ConfigElement is { } config && Has(config, "ItemContainer") && Has(config, "LightComponent") && Has(config, "PowerContainer");
            detonators[prefab] = yes;
        }
        return yes;

        static bool Has(ContentXElement config, string component) =>
            config.Elements().Any(e => e.Name.LocalName.Equals(component, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The farthest explosion anywhere in the item's definition, display units (0: it does not explode).</summary>
    private float Blast(ItemPrefab prefab)
    {
        if (!blasts.TryGetValue(prefab, out float reach))
        {
            reach = 0f;
            if (prefab.ConfigElement is { } config)
            {
                foreach (ContentXElement element in config.Descendants())
                {
                    if (element.Name.LocalName.Equals("Explosion", StringComparison.OrdinalIgnoreCase))
                    {
                        reach = MathF.Max(reach, element.GetAttributeFloat("range", 0f));
                    }
                }
            }
            blasts[prefab] = reach;
        }
        return reach;
    }

    /// <summary>Every target of the active missions (<see cref="MissionTargets"/>) and the scripted objectives' items.</summary>
    private void ScanWanted(Character me)
    {
        wanted.Clear();
        keys.Clear();
        context.Scene.MarkedItems.Clear();
        MissionTargets.Collect(me, targets);
        foreach (Character.ObjectiveEntity objective in me.ActiveObjectiveEntities)
        {
            if (objective.Entity is Item { Removed: false } item && !targets.Any(t => t.Subject == item) && item.GetRootInventoryOwner() != me)
            {
                Entity? owner = item.GetRootInventoryOwner();
                targets.Add(new MissionTarget(owner is Item or Character ? owner : item, item, TargetKind.Fetch, item.Name));
            }
        }
        foreach (MissionTarget target in targets)
        {
            string where = target.Subject is Item item
                ? item.ParentInventory?.Owner switch
                {
                    Character { IsDead: true } body => Format("intel.where.body", body.DisplayName),
                    Character holder => Format("intel.where.with", holder.DisplayName),
                    Item container => Format("intel.where.in", container.Name),
                    _ => Texts.Get("intel.where.floor"),
                }
                : "";
            string title = kindWords[target.Kind] + "  " + target.Name;
            wanted.Add(new Wanted(target, where, title, KeyOf(title + "\n" + where), KeyOf(title)));
            context.Scene.MarkedItems.Add((target.Anchor, target.Name, KindColor(target.Kind)));
        }
    }

    /// <summary>The same number for the same words, this scan.</summary>
    private int KeyOf(string words)
    {
        if (!keys.TryGetValue(words, out int key))
        {
            keys[words] = key = keys.Count;
        }
        return key;
    }

    /// <summary>Each kind of target in its own colour: gold to bring or collect, red to destroy or kill, green to rescue, cyan to scan or fix.</summary>
    internal static Color KindColor(TargetKind kind) => kind switch
    {
        TargetKind.Destroy or TargetKind.Kill => Theme.Hostile,
        TargetKind.Rescue => Theme.Friendly,
        TargetKind.Scan or TargetKind.Fix => Theme.Self,
        _ => Theme.Lock,
    };

#if SPECIAL
    /// <summary>The server's lines heard since the last scan: the newest one of this round names the traitors.</summary>
    private void ReadServer()
    {
        Level? level = Level.Loaded;
        string key = IntelProtocol.RoundKey(level?.Seed);
        while (Inbox.TryDequeue(out var heard))
        {
            if (level is null || !ReferenceEquals(heard.Level, level) || !IntelProtocol.TryParse(heard.Line, out string lineRound, out List<ushort> ids) || lineRound != key)
            {
                continue;
            }
            traitors.Clear();
            foreach (ushort id in ids)
            {
                if (Entity.FindEntityByID(id) is Character character)
                {
                    traitors.Add(character);
                }
            }
        }
    }

    /// <summary>
    /// Once a round, as the visor first switches on in a game with traitors: ask the server (it also tells on its own when
    /// it picks them; asking covers a player who joined after). Only who may ask asks, so nothing is refused.
    /// </summary>
    private void AskServer()
    {
        if (!context.Settings.Current.Hud.Traitors || askedRound == round || GameMain.Client is not { } client || client.ServerSettings is not { TraitorProbability: > 0f }
            || !client.IsServerOwner && !client.HasConsoleCommandPermission(IntelProtocol.Command.ToIdentifier()))
        {
            return;
        }
        askedRound = round;
        client.SendConsoleCommand(IntelProtocol.Command);
    }
#endif

    private void ScanSuspects(Character me)
    {
        Dictionary<Character, Suspicion> suspects = context.Briefing.Suspects;
        suspects.Clear();
        if (GameMain.GameSession?.Missions is { } missions && Terrorists is not null)
        {
            foreach (Mission mission in missions)
            {
                if (EscortMission!.IsInstanceOfType(mission) && Terrorists.GetValue(mission) is List<Character> rebels)
                {
                    foreach (Character character in rebels)
                    {
                        if (character is { Removed: false, IsDead: false } && character != me)
                        {
                            suspects[character] = Suspicion.Rebel;
                        }
                    }
                }
            }
        }
#if SPECIAL
        if (!context.Settings.Current.Hud.Traitors)
        {
            return; // the player chose not to know (the server's word is still kept, should they change their mind)
        }
        foreach (Character character in traitors)
        {
            if (character is { Removed: false, IsDead: false } && character != me)
            {
                suspects[character] = Suspicion.Traitor;
            }
        }
#endif
    }

    public void DrawHud(SpriteBatch spriteBatch, Camera cam)
    {
        // The scan runs 4 times a second; the sight is read every frame, so the marks go with smart vision at once.
        if (!active || Character.Controlled is not { } me || context.Settings.Current.Camera.Sight != SightMode.NightVision)
        {
            return;
        }
        float s = Draw.Scale;
        float width = MathF.Max(1f, Theme.Stroke * 1.2f * s);
        // In order of what matters most: a label laid out first keeps its place, later ones move clear of it.
        DrawBombs(spriteBatch, cam, s, width);
        DrawSuspects(spriteBatch, cam, s, width);
        DrawWanted(spriteBatch, cam, me, s, width);
    }

    /// <summary>A distance in display units as whole metres.</summary>
    private static int Metres(float distance) => (int)MathF.Round(distance / 100f);

    /// <summary>
    /// A ring at the blast's reach that beats faster as the time runs out, the time in large figures over the detonator,
    /// what it holds under it; off screen, an arrow at the edge with the time.
    /// </summary>
    private void DrawBombs(SpriteBatch sb, Camera cam, float s, float width)
    {
        bombTimes.Begin(s);
        bombContents.Begin(s);
        foreach (Bomb bomb in bombs)
        {
            if (bomb.Item.Removed)
            {
                continue;
            }
            Vector2 world = (bomb.Item.GetRootInventoryOwner() ?? bomb.Item).WorldPosition;
            float left = bomb.Seconds ?? 10f;
            float beat = 0.6f + 0.4f * MathF.Sin((float)Timing.TotalTime * MathHelper.TwoPi * (left < 3f ? 4f : left < 10f ? 2f : 1f));
            var (time, timeSize) = bomb.Seconds is { } t ? context.TextCache.Tenths(seconds, (int)MathF.Ceiling(t * 10f)) : (armed, context.TextCache.Measure(armed));
            Vector2 point = cam.WorldToScreen(world);
            if (!ScreenEdge.OnScreen(point))
            {
                if (ScreenEdge.Toward(point, 40f * s, out Vector2 tip, out Vector2 direction))
                {
                    Draw.Chevron(sb, tip, direction, 12f * s, BombColor, width * 1.4f);
                    Draw.Warning(sb, tip - direction * 24f * s, 7f * s, BombColor, width);
                    Vector2 at = tip - direction * 36f * s;
                    at.Y += bombTimes.PlaceAtEdge(at - timeSize / 2f, at + timeSize / 2f, direction);
                    Draw.Text(sb, GUIStyle.SmallFont, time, at, BombColor, new Vector2(0.5f, 0.5f), timeSize);
                }
                continue;
            }
            if (bomb.Reach > 0f)
            {
                float radius = MathF.Max(bomb.Reach * cam.Zoom, 6f * s);
                Draw.Ring(sb, point, radius, BombColor * (0.35f + 0.35f * beat), width, 48);
                Draw.Ring(sb, point, radius * (0.25f + 0.75f * ((float)Timing.TotalTime % 1f)), BombColor * 0.25f, width, 48);
            }
            Draw.Warning(sb, point, 9f * s, BombColor * beat, width * 1.2f);
            // The time on a dark plate over the detonator, so it reads over any background; what it holds and the blast's
            // reach under it.
            var plate = new Vector2(timeSize.X + 10f * s, timeSize.Y + 3f * s);
            Vector2 plateBottom = bombTimes.Place(sb, point - new Vector2(0f, 10f * s), plate, BombColor * 0.6f, width);
            Draw.Fill(sb, plateBottom - new Vector2(plate.X / 2f, plate.Y), plateBottom + new Vector2(plate.X / 2f, 0f), Theme.Shadow * 0.6f);
            Draw.Text(sb, GUIStyle.SmallFont, time, plateBottom - new Vector2(0f, 1f * s), BombColor, new Vector2(0.5f, 1f), timeSize);
            Vector2 contentsSize = context.TextCache.Measure(bomb.Contents);
            var (reach, reachSize) = bomb.Reach > 0f ? context.TextCache.Number(metres, Metres(bomb.Reach)) : ("", Vector2.Zero);
            Vector2 under = bombContents.Place(sb, point + new Vector2(0f, 11f * s),
                new Vector2(MathF.Max(contentsSize.X, reachSize.X), contentsSize.Y + reachSize.Y), BombColor * 0.6f, width);
            Draw.Text(sb, GUIStyle.SmallFont, bomb.Contents, under, BombColor * 0.85f, new Vector2(0.5f, 0f), contentsSize);
            if (reach.Length > 0)
            {
                Draw.Text(sb, GUIStyle.SmallFont, reach, under + new Vector2(0f, contentsSize.Y), Theme.Ink * 0.7f, new Vector2(0.5f, 0f), reachSize);
            }
        }
    }

    /// <summary>
    /// A pin on each target in its kind's colour: the kind's word and the name over it, where it lies and the distance; a
    /// person or creature gets a crosshair on the body instead of a pin. Targets close together whose labels say the same
    /// share one, over a comb joining their marks, with how many and the distances from the nearest to the farthest.
    /// Off screen, arrows at the edge for the nearest few, the same lying the same way as one.
    /// </summary>
    private void DrawWanted(SpriteBatch sb, Camera cam, Character me, float s, float width)
    {
        labelled.Clear();
        pointed.Clear();
        arrows.Clear();
        wantedLabels.Begin(s);
        arrowLabels.Begin(s);
        for (int i = 0; i < wanted.Count; i++)
        {
            Wanted w = wanted[i];
            MissionTarget target = w.Target;
            if (target.Subject.Removed || target.Anchor.Removed)
            {
                continue;
            }
            Vector2 world = target.Anchor.WorldPosition;
            Vector2 point = cam.WorldToScreen(world);
            float distance = Vector2.Distance(me.WorldPosition, world);
            Vector2 distanceSize = context.TextCache.Number(metres, Metres(distance)).Size;
            if (!ScreenEdge.OnScreen(point))
            {
                if (ScreenEdge.Toward(point, 40f * s, out Vector2 tip, out Vector2 direction))
                {
                    // The arrow's words around a point back from its tip: the name over it, the distance under it.
                    Vector2 text = tip - direction * 22f * s;
                    Vector2 nameSize = context.TextCache.Measure(target.Name);
                    float half = MathF.Max(nameSize.X, distanceSize.X) / 2f;
                    arrowLabels.Add(target.Subject.ID, w.Named, text, text - new Vector2(half, nameSize.Y), text + new Vector2(half, distanceSize.Y), distance);
                    pointed.Add(i);
                    arrows.Add((tip, direction));
                }
                continue;
            }
            Color color = KindColor(target.Kind);
            Vector2 top;
            float mark;
            if (target.Subject is Character)
            {
                // A crosshair on the body: the person moves, a pin would trail.
                float r = 11f * s;
                Draw.Ring(sb, point, r, color, width, 20);
                Draw.Line(sb, point - new Vector2(r + 5f * s, 0f), point - new Vector2(r - 4f * s, 0f), color, width);
                Draw.Line(sb, point + new Vector2(r - 4f * s, 0f), point + new Vector2(r + 5f * s, 0f), color, width);
                Draw.Line(sb, point - new Vector2(0f, r + 5f * s), point - new Vector2(0f, r - 4f * s), color, width);
                top = point - new Vector2(0f, r + 5f * s);
                mark = 2f * r + 5f * s;
            }
            else
            {
                // A pin: a diamond with a dot, on a short stem rising from the spot.
                Vector2 head = point - new Vector2(0f, 22f * s);
                Draw.Line(sb, point, head + new Vector2(0f, 6f * s), color * 0.8f, width);
                Draw.Dot(sb, point, 2f * s, color);
                Draw.Diamond(sb, head, 6f * s, color, width * 1.2f);
                Draw.Dot(sb, head, 2f * s, color);
                top = head - new Vector2(0f, 6f * s);
                mark = 28f * s;
            }
            wantedLabels.Add(target.Subject.ID, w.Key, top, LabelSize(w, context.TextCache.Measure(w.Title), distanceSize), distance, mark);
            labelled.Add(i);
        }
        wantedLabels.Join();
        for (int n = 0; n < wantedLabels.Groups; n++)
        {
            DrawWantedLabel(sb, wantedLabels[n], s, width);
        }
        arrowLabels.Join(byDistance: true);
        for (int n = 0; n < Math.Min(MaxArrows, arrowLabels.Groups); n++)
        {
            LabelSet.Group group = arrowLabels[n];
            MissionTarget target = wanted[pointed[group.First]].Target;
            Color color = KindColor(target.Kind);
            // Each its own arrow, one set of words for them all, between them.
            for (int k = group.First; k < pointed.Count; k++)
            {
                if (arrowLabels.GroupOf(k) == group.First)
                {
                    Draw.Chevron(sb, arrows[k].Tip, arrows[k].Direction, 10f * s, color, width * 1.3f);
                }
            }
            var text = new Vector2(group.Middle, (group.Top + group.Bottom) / 2f);
            var (name, nameSize) = group.Count > 1 ? context.TextCache.Times(target.Name, group.Count) : (target.Name, context.TextCache.Measure(target.Name));
            var (distance, distanceSize) = context.TextCache.Range(metres, Metres(group.Near), Metres(group.Far));
            float half = MathF.Max(nameSize.X, distanceSize.X) / 2f;
            text.Y += arrowLabels.PlaceAtEdge(text - new Vector2(half, nameSize.Y), text + new Vector2(half, distanceSize.Y), arrows[group.First].Direction);
            Draw.Text(sb, GUIStyle.SmallFont, name, text, color, new Vector2(0.5f, 1f), nameSize);
            Draw.Text(sb, GUIStyle.SmallFont, distance, text, Theme.Ink * 0.75f, new Vector2(0.5f, 0f), distanceSize);
        }
    }

    /// <summary>A target's label: the kind and the name over where it lies over the distance.</summary>
    private Vector2 LabelSize(in Wanted w, Vector2 titleSize, Vector2 distanceSize)
    {
        Vector2 whereSize = w.Where.Length > 0 ? context.TextCache.Measure(w.Where) : Vector2.Zero;
        return new Vector2(MathF.Max(titleSize.X, MathF.Max(whereSize.X, distanceSize.X)), titleSize.Y + whereSize.Y + distanceSize.Y);
    }

    /// <summary>The label over a target, or over the comb joining the marks of several of the same close together.</summary>
    private void DrawWantedLabel(SpriteBatch sb, in LabelSet.Group group, float s, float width)
    {
        Wanted w = wanted[labelled[group.First]];
        Color color = KindColor(w.Target.Kind);
        var (title, titleSize) = group.Count > 1 ? context.TextCache.Times(w.Title, group.Count) : (w.Title, context.TextCache.Measure(w.Title));
        var (distance, distanceSize) = context.TextCache.Range(metres, Metres(group.Near), Metres(group.Far));
        Vector2 at = wantedLabels.Point(group.First);
        if (group.Count > 1)
        {
            at = new Vector2(group.Middle, group.Top - Callouts.CombRise * s);
            Draw.Comb(sb, wantedLabels.Points(group), at.Y, color * 0.7f, width);
        }
        Vector2 label = wantedLabels.Place(sb, at, LabelSize(w, titleSize, distanceSize), color * 0.6f, width);
        Draw.Text(sb, GUIStyle.SmallFont, distance, label, Theme.Ink * 0.75f, new Vector2(0.5f, 1f), distanceSize);
        label.Y -= distanceSize.Y;
        if (w.Where.Length > 0)
        {
            Vector2 whereSize = context.TextCache.Measure(w.Where);
            Draw.Text(sb, GUIStyle.SmallFont, w.Where, label, Theme.Ink * 0.8f, new Vector2(0.5f, 1f), whereSize);
            label.Y -= whereSize.Y;
        }
        Draw.Text(sb, GUIStyle.SmallFont, title, label, color, new Vector2(0.5f, 1f), titleSize);
    }

    /// <summary>
    /// Over the head of each rebel or traitor in view: a warning sign and the word; several of them close together share
    /// one, with how many, over a comb joining their heads.
    /// </summary>
    private void DrawSuspects(SpriteBatch sb, Camera cam, float s, float width)
    {
        tagged.Clear();
        suspectTags.Begin(s);
        foreach (var (character, suspicion) in context.Briefing.Suspects)
        {
            if (character.Removed || character.IsDead)
            {
                continue;
            }
            float top = character.DrawPosition.Y;
            foreach (Limb limb in character.AnimController.Limbs)
            {
                if (!limb.IsSevered && !limb.Hidden)
                {
                    top = MathF.Max(top, limb.DrawPosition.Y);
                }
            }
            Vector2 over = cam.WorldToScreen(new Vector2(character.DrawPosition.X, top)) - new Vector2(0f, 12f * s);
            if (!ScreenEdge.OnScreen(over, 40f * s))
            {
                continue;
            }
            suspectTags.Add(character.ID, (int)suspicion, over, TagSize(context.TextCache.Measure(Word(suspicion)), s), 0f, 12f * s);
            tagged.Add(suspicion);
        }
        suspectTags.Join();
        for (int n = 0; n < suspectTags.Groups; n++)
        {
            LabelSet.Group group = suspectTags[n];
            string word = Word(tagged[group.First]);
            var (text, size) = group.Count > 1 ? context.TextCache.Times(word, group.Count) : (word, context.TextCache.Measure(word));
            Vector2 at = suspectTags.Point(group.First);
            if (group.Count > 1)
            {
                at = new Vector2(group.Middle, group.Top - Callouts.CombRise * s);
                Draw.Comb(sb, suspectTags.Points(group), at.Y, SuspectColor * 0.7f, width);
            }
            Vector2 label = suspectTags.Place(sb, at, TagSize(size, s), SuspectColor * 0.6f, width);
            Draw.Warning(sb, label - new Vector2(size.X / 2f + 10f * s, size.Y / 2f), 6f * s, SuspectColor, width);
            Draw.Text(sb, GUIStyle.SmallFont, text, label, SuspectColor, new Vector2(0.5f, 1f), size);
        }

        string Word(Suspicion suspicion) => suspicion == Suspicion.Traitor ? traitor : rebel;
    }

    /// <summary>A suspect's tag: the word with the warning sign on its left, kept centred.</summary>
    private static Vector2 TagSize(Vector2 word, float s) => new(word.X + 32f * s, word.Y);

    private static string Format(string key, params object[] arguments) => Texts.Localizer.Format(key, arguments);
}
