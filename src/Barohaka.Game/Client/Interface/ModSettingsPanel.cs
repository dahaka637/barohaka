using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Barohaka.Core.Settings;
using Barohaka.Diagnostics;
using Barohaka.Settings;
using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace Barohaka.Interface;

/// <summary>
/// The public edition's options in the game's Mod settings tab (docs/adr/0015): Barohaka's keys and the overlay's size
/// and opacity; everything else is in the F4 menu. One setting registered with the game's plugin settings service draws
/// the whole page (with the game's own widgets) and follows the menu's contract over a pending copy: Apply saves it to
/// Barohaka's settings file, the only store (the game keeps nothing of it); Cancel or Close drops it.
/// </summary>
internal sealed class ModSettingsPanel(SettingsStore store) : ISetting
{
    private BarohakaSettings? pending;
    private SettingsForm? form;
    private GUIFrame? page;

    public Identifier Identifier { get; } = "barohaka".ToIdentifier();

    public SettingSyncMode SyncMode => SettingSyncMode.NoSync;

    public SettingIsAllowedToSetDelegate IsAllowedToSet { get; } = static (_, _) => true;

    /// <summary>Asked by the menu every frame (its Apply button and the Cancel/Close word).</summary>
    public bool HasPendingChanges => pending is not null && Differs(pending, store.Current);

    public bool IsDirty { get; set; }

    /// <summary>The page is drawn by <see cref="Draw"/> (the service's whole-page hook), not row by row.</summary>
    public bool ShowInUI { get; set; }

    /// <summary>Registers the page with the plugin's settings service. Never throws: without it, the defaults and the file stand.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)] // the service finds the plugin by the assembly calling it
    public static void Register(SettingsStore store)
    {
        try
        {
            // The page is built with the Settings menu's private helpers: all there, or no page (a page that throws
            // while the menu builds would keep the player from the Mods tab).
            if (SettingsForm.Targets().FirstOrDefault(t => t.Member is null) is { Name: { } missing })
            {
                throw new MissingMemberException(missing);
            }
            ISettingsService service = PluginServiceProvider.GetService<ISettingsService>();
            var panel = new ModSettingsPanel(store);
            service.RegisterSetting(panel);
            service.OverrideUI = panel.Draw;
        }
        catch (Exception e)
        {
            Log.Warn("settings", $"the Mod settings page is off ({e.GetType().Name}: {e.Message}); the settings file still applies");
        }
    }

    /// <summary>
    /// The page, built again each time the menu shows it, on the pending copy (made when the menu first shows it). The
    /// game builds it inside the Settings menu's constructor, unguarded: a failure is logged, never thrown.
    /// </summary>
    public void Draw(GUIFrame content)
    {
        try
        {
            Build(content);
        }
        catch (Exception e)
        {
            Log.Error("settings", e);
        }
    }

    private void Build(GUIFrame content)
    {
        form?.StopCapture();
        page = content;
        pending ??= Copy(store.Current);
        BarohakaSettings s = pending;
        form = new SettingsForm(s, () => { });
        // First in the list: the list updates only the children inside its frame, and the page fills it.
        form.Attach(content);
        var layout = new GUILayoutGroup(new RectTransform(Vector2.One, content.RectTransform));
        form.Label(layout, "settings.section.keys");
        form.Keys(layout, Edition.Keys);
        form.Spacer(layout);
        form.Label(layout, "settings.section.hud");
        form.Slide(layout, "settings.hud.scale", 0.6f, 2f, 29, s.Hud.Scale, v => s.Hud.Scale = v);
        form.Slide(layout, "settings.hud.opacity", 0.2f, 1f, 17, s.Hud.Opacity, v => s.Hud.Opacity = v);
    }

    /// <summary>The menu's Apply: the pending copy's page into the settings file.</summary>
    public void Apply()
    {
        if (pending is not { } edited || !Differs(edited, store.Current))
        {
            return;
        }
        store.Update(current => Take(edited, current));
    }

    /// <summary>The menu's Cancel or Close: the edits go.</summary>
    public void Revert()
    {
        form?.StopCapture();
        form = null;
        pending = null;
        page = null;
    }

    /// <summary>
    /// The menu's Reset button sets the page back to the defaults, pending until Apply. The game also calls this whenever
    /// it reloads mod settings (after leaving a server): with the page not shown (every close of the menu reverts it),
    /// nothing changes, so no key is ever lost.
    /// </summary>
    public void ResetToDefault()
    {
        if (page is not { } shown)
        {
            return;
        }
        try
        {
            pending = Take(new BarohakaSettings(), Copy(pending ?? store.Current));
            shown.ClearChildren();
            Build(shown);
            shown.RectTransform.RecalculateChildren(resize: true);
        }
        catch (Exception e)
        {
            Log.Error("settings", e);
        }
    }

    // Barohaka's own file holds the page: the game saves and sends nothing of it.
    public bool ShouldSave() => false;

    public void Load(XElement element)
    {
    }

    public void Save(XElement element)
    {
    }

    public void WriteMessage(IWriteMessage writeMessage)
    {
    }

    public void ReadMessage(IReadMessage readMessage)
    {
    }

    public void AddUI(GUIFrame content) => Draw(content);

    private static BarohakaSettings Take(BarohakaSettings from, BarohakaSettings to) => ModSettingsPage.Take(from, to, Edition.Keys);

    private static bool Differs(BarohakaSettings a, BarohakaSettings b) => ModSettingsPage.Differs(a, b, Edition.Keys);

    private static BarohakaSettings Copy(BarohakaSettings settings)
    {
        SettingsCodec.Read(SettingsCodec.Write(settings), out BarohakaSettings copy, out _, out _);
        return copy;
    }
}
