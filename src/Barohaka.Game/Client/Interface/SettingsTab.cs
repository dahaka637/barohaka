using System.Collections;
using System.Reflection;
using Barohaka.Core.Settings;
using Barohaka.Diagnostics;
using Barohaka.Localization;
using Barohaka.Runtime;
using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace Barohaka.Interface;

/// <summary>
/// A "Barohaka" tab in the game's Settings menu, built with the menu's own widget helpers so it looks native. Changes are
/// edited on a copy and follow the menu's contract: Apply saves them to Barohaka's settings file, Cancel or Close discards
/// them (docs/adr/0006). The menu is internal to the game; every member used is listed in <see cref="Targets"/>.
/// </summary>
internal sealed class SettingsTab(ClientRuntime runtime)
{
    /// <summary>Enum value used for the tab; far from the game's own values.</summary>
    private const int TabValue = 0xB0;

    private static readonly Type? Menu = AccessTools.TypeByName("Barotrauma.SettingsMenu");
    private static readonly Type? TabType = Menu is null ? null : AccessTools.Inner(Menu, "Tab");

    private static readonly Vector2[] Axes = [Vector2.UnitX, -Vector2.UnitX, Vector2.UnitY, -Vector2.UnitY];

    // Edit state of the open menu, owned by the runtime (one menu at a time).
    private BarohakaSettings? pending;
    private string committed = "";

    // The game asks HasUnsavedChanges every GUI frame; the comparison is redone only after a widget changed.
    private bool edited;
    private bool differs;

    internal static IEnumerable<(string Name, MemberInfo? Member, string? Postfix)> Targets()
    {
        yield return ("SettingsMenu..ctor", Menu is null ? null : AccessTools.GetDeclaredConstructors(Menu).FirstOrDefault(c => c.GetParameters().Length == 2), nameof(ConstructorPostfix));
        yield return ("SettingsMenu.HasUnsavedChanges", Menu is null ? null : AccessTools.Method(Menu, "HasUnsavedChanges"), nameof(UnsavedPostfix));
        yield return ("SettingsMenu.ApplyInstalledModChanges", Menu is null ? null : AccessTools.Method(Menu, "ApplyInstalledModChanges"), nameof(ApplyPostfix));
        yield return ("SettingsMenu.Close", Menu is null ? null : AccessTools.Method(Menu, "Close"), nameof(ClosePostfix));
        yield return ("SettingsMenu.tabContents", Menu is null ? null : AccessTools.Field(Menu, "tabContents"), null);
        yield return ("SettingsMenu.tabber", Menu is null ? null : AccessTools.Field(Menu, "tabber"), null);
        yield return ("SettingsMenu.contentFrame", Menu is null ? null : AccessTools.Field(Menu, "contentFrame"), null);
        yield return ("SettingsMenu.SelectTab", Menu is null ? null : AccessTools.Method(Menu, "SelectTab"), null);
        yield return ("SettingsMenu.CreateSidebars", Menu is null ? null : AccessTools.Method(Menu, "CreateSidebars"), null);
        yield return ("SettingsMenu.Tickbox", Menu is null ? null : AccessTools.Method(Menu, "Tickbox"), null);
        yield return ("SettingsMenu.Slider", Menu is null ? null : AccessTools.Method(Menu, "Slider"), null);
        yield return ("SettingsMenu.Dropdown", Menu is null ? null : AccessTools.Method(Menu, "Dropdown"), null);
        yield return ("SettingsMenu.Label", Menu is null ? null : AccessTools.Method(Menu, "Label"), null);
        yield return ("SettingsMenu.Spacer", Menu is null ? null : AccessTools.Method(Menu, "Spacer"), null);
        yield return ("SettingsMenu.Tab", TabType, null);
    }

    public static void Install(Harmony harmony)
    {
        foreach (var (name, member, postfix) in Targets())
        {
            if (member is null)
            {
                throw new MissingMemberException(name);
            }
            if (postfix is not null)
            {
                harmony.Patch((MethodBase)member, postfix: new HarmonyMethod(typeof(SettingsTab), postfix));
            }
        }
    }

    private static void ConstructorPostfix(object __instance)
    {
        try
        {
            ClientRuntime.Instance?.Tab.Build(__instance);
        }
        catch (Exception e)
        {
            Log.Error("settings", e);
        }
    }

    private void Build(object menu)
    {
        committed = SettingsCodec.Write(runtime.Settings.Current);
        SettingsCodec.Read(committed, out BarohakaSettings copy, out _, out _);
        pending = copy;
        edited = false;
        differs = false;

        var tabber = (GUILayoutGroup)AccessTools.Field(Menu, "tabber").GetValue(menu)!;
        var contentFrame = (GUIFrame)AccessTools.Field(Menu, "contentFrame").GetValue(menu)!;
        var contents = (IDictionary)AccessTools.Field(Menu, "tabContents").GetValue(menu)!;
        object tab = Enum.ToObject(TabType!, TabValue);

        var content = new GUIFrame(new RectTransform(Vector2.One * 0.95f, contentFrame.RectTransform, Anchor.Center, Pivot.Center), style: null) { Visible = false };
        // The game's tab buttons are bare 64 px icons tinted by state; Barohaka's is a vector reticle tinted the same way.
        var button = new GUIButton(new RectTransform(Vector2.One, tabber.RectTransform, Anchor.TopLeft, Pivot.TopLeft, scaleBasis: ScaleBasis.Smallest),
            "", Alignment.Center, style: null)
        {
            ToolTip = Texts.Get("mod.name"),
            OnClicked = (_, _) =>
            {
                AccessTools.Method(Menu, "SelectTab").Invoke(menu, [tab]);
                return false;
            },
        };
        button.RectTransform.MaxSize = RectTransform.MaxPoint;
        new GUICustomComponent(new RectTransform(Vector2.One, button.RectTransform), (sb, component) => DrawIcon(sb, component.Rect, button.State))
        {
            CanBeFocused = false,
        };
        contents.Add(tab, ValueTuple.Create(button, content));

        var sides = AccessTools.Method(Menu, "CreateSidebars").Invoke(null, [content, true])!;
        var left = (GUILayoutGroup)sides.GetType().GetField("Item1")!.GetValue(sides)!;
        var right = (GUILayoutGroup)sides.GetType().GetField("Item2")!.GetValue(sides)!;
        BarohakaSettings s = pending;

        Label(left, "settings.section.modules");
        Tick(left, "settings.vision", s.General.Vision, v => s.General.Vision = v);
        Tick(left, "settings.spawn", s.General.Spawn, v => s.General.Spawn = v);
        Spacer(left);
        Label(left, "settings.section.aim");
        Tick(left, "settings.aim.predict", s.Aim.Predict, v => s.Aim.Predict = v);
        Tick(left, "settings.aim.lock", s.Aim.Lock, v => s.Aim.Lock = v);
        Choice(left, "settings.aim.targets", Enum.GetValues<TargetFilter>(), s.Aim.Targets, v => s.Aim.Targets = v, v => Texts.Get($"settings.aim.targets.{v}"));
        Choice(left, "settings.aim.binding", ["Mouse4", "Mouse5", "MiddleMouse", "Q", "E", "R", "F", "LeftAlt"], s.Aim.LockBinding, v => s.Aim.LockBinding = v, v => v);
        Tick(left, "settings.aim.latency", s.Aim.LatencyCompensation, v => s.Aim.LatencyCompensation = v);
        Tick(left, "settings.aim.weakpoints", s.Aim.WeakPoints, v => s.Aim.WeakPoints = v);
        Tick(left, "settings.aim.trajectory", s.Aim.ShowTrajectory, v => s.Aim.ShowTrajectory = v);
        Tick(left, "settings.aim.handLine", s.Aim.HandLine, v => s.Aim.HandLine = v);
        Choice(left, "settings.aim.zoom", AimSettings.WeaponZoomSteps, s.Aim.WeaponZoom, v => s.Aim.WeaponZoom = v,
            v => v <= 1f ? Texts.Get("settings.aim.zoom.default") : $"{v.ToString(System.Globalization.CultureInfo.InvariantCulture)}×");
        Spacer(left);
        Label(left, "settings.section.language");
        Choice(left, "settings.language", ["auto", .. Texts.Localizer.Languages.OrderBy(l => l)], s.General.Language, v => s.General.Language = v,
            v => v == "auto" ? Texts.Get("settings.language.auto") : v);

        Label(right, "settings.section.hud");
        Slide(right, "settings.hud.scale", 0.6f, 2f, 29, s.Hud.Scale, v => s.Hud.Scale = v);
        Slide(right, "settings.hud.opacity", 0.2f, 1f, 17, s.Hud.Opacity, v => s.Hud.Opacity = v);
        Tick(right, "settings.hud.arrows", s.Hud.ThreatArrows, v => s.Hud.ThreatArrows = v);
        Tick(right, "settings.hud.tracers", s.Hud.Tracers, v => s.Hud.Tracers = v);
        Tick(right, "settings.hud.grenades", s.Hud.Grenades, v => s.Hud.Grenades = v);
        Tick(right, "settings.hud.diagnostics", s.Hud.Diagnostics, v => s.Hud.Diagnostics = v);
        Spacer(right);
        Label(right, "settings.section.map");
        Tick(right, "settings.sonar.enhanced", s.Sonar.Enhanced, v => s.Sonar.Enhanced = v);
        Choice(right, "settings.map.corner", Enum.GetValues<ScreenCorner>(), s.Map.Corner, v => s.Map.Corner = v, v => Texts.Get($"settings.corner.{v}"));
        Spacer(right);
        Label(right, "settings.section.camera");
        Slide(right, "settings.camera.speed", 0.25f, 4f, 16, s.Camera.Speed, v => s.Camera.Speed = v);
        Choice(right, "settings.camera.sight", Enum.GetValues<SightMode>(), s.Camera.Sight, v => s.Camera.Sight = v, v => Texts.Get($"settings.camera.sight.{v}"));
        Choice(right, "settings.camera.sightkey", ["F", "J", "K", "U", "Y", "I", "O", "P", "B"], s.Camera.SightBinding, v => s.Camera.SightBinding = v, v => v);

        left.Recalculate();
        right.Recalculate();
        tabber.Recalculate();
    }

    /// <summary>The tab icon: a ring, four ticks and a centre dot, in the game's tab colours for each state.</summary>
    private static void DrawIcon(Microsoft.Xna.Framework.Graphics.SpriteBatch sb, Rectangle rect, GUIComponent.ComponentState state)
    {
        Color color = state switch
        {
            GUIComponent.ComponentState.Selected or GUIComponent.ComponentState.HoverSelected => Color.White,
            GUIComponent.ComponentState.Hover => new Color(220, 220, 220),
            GUIComponent.ComponentState.Pressed => new Color(100, 100, 100),
            _ => new Color(169, 212, 187),
        };
        Vector2 center = rect.Center.ToVector2();
        float size = MathF.Min(rect.Width, rect.Height);
        // A dark tile like the game's tab icons sit on.
        Vector2 tile = new(size * 0.9f);
        GUI.DrawRectangle(sb, center - tile / 2f, tile, new Color(38, 44, 41, 235), isFilled: true);
        GUI.DrawRectangle(sb, center - tile / 2f, tile, new Color(74, 86, 80, 255), isFilled: false, thickness: MathF.Max(1f, size * 0.015f));
        float radius = size * 0.27f, width = MathF.Max(2f, size * 0.05f);
        int segments = 28;
        for (int i = 0; i < segments; i++)
        {
            float a0 = MathHelper.TwoPi * i / segments, a1 = MathHelper.TwoPi * (i + 1) / segments;
            GUI.DrawLine(sb, center + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * radius, center + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * radius, color, width: width);
        }
        foreach (Vector2 axis in Axes)
        {
            GUI.DrawLine(sb, center + axis * (radius * 0.55f), center + axis * (radius * 1.45f), color, width: width);
        }
        GUI.DrawRectangle(sb, center - new Vector2(width), new Vector2(width * 2f), color, isFilled: true);
    }

    private static void Label(GUILayoutGroup parent, string key) =>
        AccessTools.Method(Menu, "Label").Invoke(null, [parent, (LocalizedString)Texts.Get(key), GUIStyle.SubHeadingFont]);

    private static void Spacer(GUILayoutGroup parent) => AccessTools.Method(Menu, "Spacer").Invoke(null, [parent, 0.03f]);

    private void Tick(GUILayoutGroup parent, string key, bool value, Action<bool> set) =>
        AccessTools.Method(Menu, "Tickbox").Invoke(null, [parent, (LocalizedString)Texts.Get(key), (LocalizedString)Texts.Get(key + ".tooltip"), value, Edit(set)]);

    /// <summary>Wraps a setter so the tab knows its copy changed.</summary>
    private Action<T> Edit<T>(Action<T> set) => value =>
    {
        set(value);
        edited = true;
    };

    private void Slide(GUILayoutGroup parent, string key, float min, float max, int steps, float value, Action<float> set)
    {
        Label(parent, key);
        Func<float, string> text = v => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        AccessTools.Method(Menu, "Slider").Invoke(null, [parent, new Vector2(min, max), steps, text, value, Edit(set), null]);
    }

    private void Choice<T>(GUILayoutGroup parent, string key, IReadOnlyList<T> values, T value, Action<T> set, Func<T, string> name)
    {
        Label(parent, key);
        Func<T, LocalizedString> text = v => name(v);
        AccessTools.Method(Menu, "Dropdown").MakeGenericMethod(typeof(T)).Invoke(null, [parent, text, null, values, value, Edit(set)]);
    }

    private static void UnsavedPostfix(ref bool __result)
    {
        try
        {
            if (ClientRuntime.Instance?.Tab is { } tab)
            {
                __result |= tab.HasPendingChanges();
            }
        }
        catch (Exception e)
        {
            Log.Error("settings", e);
        }
    }

    private bool HasPendingChanges()
    {
        if (pending is null)
        {
            return false;
        }
        if (edited)
        {
            edited = false;
            differs = SettingsCodec.Write(pending) != committed;
        }
        return differs;
    }

    private static void ApplyPostfix()
    {
        try
        {
            ClientRuntime.Instance?.Tab.Apply();
        }
        catch (Exception e)
        {
            Log.Error("settings", e);
        }
    }

    private void Apply()
    {
        if (pending is null)
        {
            return;
        }
        string json = SettingsCodec.Write(pending);
        // The sight is also switched in game (F, Ctrl+L, and off again at every spawn) while the menu is open: it is taken
        // from the tab only when changed there, else the live one stays.
        SettingsCodec.Read(committed, out BarohakaSettings opened, out _, out _);
        bool sightEdited = pending.Camera.Sight != opened.Camera.Sight;
        runtime.Settings.Update(current =>
        {
            SightMode live = current.Camera.Sight;
            Copy(json, current);
            if (!sightEdited)
            {
                current.Camera.Sight = live;
            }
        });
        committed = SettingsCodec.Write(runtime.Settings.Current);
        edited = true;
    }

    private static void ClosePostfix()
    {
        if (ClientRuntime.Instance?.Tab is { } tab)
        {
            tab.pending = null;
        }
    }

    /// <summary>Copies every section of <paramref name="json"/> into <paramref name="target"/> (the store keeps its instance).</summary>
    private static void Copy(string json, BarohakaSettings target)
    {
        SettingsCodec.Read(json, out BarohakaSettings source, out _, out _);
        target.General = source.General;
        target.Aim = source.Aim;
        target.Hud = source.Hud;
        target.Sonar = source.Sonar;
        // The map's open state and range are toggled in game (M/N), not in this tab.
        target.Map.Corner = source.Map.Corner;
        target.Map.ToggleBinding = source.Map.ToggleBinding;
        target.Map.RangeBinding = source.Map.RangeBinding;
        target.Camera = source.Camera;
    }
}
