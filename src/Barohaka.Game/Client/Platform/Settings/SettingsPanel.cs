using System.Xml.Linq;
using Barohaka.Core.Settings;
using Barohaka.Platform;
using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace Barohaka.Client.Platform.Settings;

/// <summary>
/// The mod's page in the game's Mod settings tab (G2, docs/adr/0015): its keys and the overlay's size and opacity;
/// everything else is in the quick options. One setting registered with the game's plugin settings service draws the
/// whole page (its whole-page hook) and follows the menu's contract over a pending copy: Apply writes it to the mod's
/// settings file, the only store (the game keeps and sends nothing of it); Cancel or Close drops it; Reset sets the page
/// back to the defaults, pending until Apply.
/// </summary>
internal sealed class SettingsPanel(Func<ModSettings> current, Action<Action<ModSettings>> change, Texts texts, Action<Exception> report) : ISetting
{
    private ModSettings? pending;
    private SettingsForm? form;
    private GUIFrame? page;
    private ISettingsService? service;

    /// <summary>True while a key button waits for a key (Escape then cancels it, not the menu).</summary>
    public bool Capturing => form?.Capturing == true;

    public Identifier Identifier { get; } = "barohaka".ToIdentifier();

    public SettingSyncMode SyncMode => SettingSyncMode.NoSync;

    public SettingIsAllowedToSetDelegate IsAllowedToSet { get; } = static (_, _) => true;

    /// <summary>Asked by the menu every frame (its Apply button).</summary>
    public bool HasPendingChanges => pending is not null && ModSettingsPage.Differs(pending, current());

    public bool IsDirty { get; set; }

    /// <summary>The page is drawn whole by <see cref="Draw"/>, not row by row.</summary>
    public bool ShowInUI { get; set; }

    /// <summary>Registers the page with the plugin's settings service; never throws (without it the file still applies).</summary>
    public void Register(Action<string> warn)
    {
        try
        {
            service = Services.Get<ISettingsService>(out string? why) ?? throw new InvalidOperationException(why ?? "no settings service");
            service.RegisterSetting(this);
            service.OverrideUI = Draw;
        }
        catch (Exception e)
        {
            warn($"the Mod settings page is off ({e.GetType().Name}: {e.Message}); the settings file still applies");
        }
    }

    /// <summary>The mod stopping: the menu draws no page of it (the game keeps the registered setting until the plugin goes).</summary>
    public void Unregister()
    {
        if (service is { } registered && registered.OverrideUI == Draw)
        {
            registered.OverrideUI = null;
        }
        Revert();
    }

    /// <summary>The page, built again each time the menu shows it (inside its constructor, unguarded: a failure is reported, never thrown).</summary>
    public void Draw(GUIFrame content)
    {
        try
        {
            Build(content);
        }
        catch (Exception e)
        {
            report(e);
        }
    }

    private void Build(GUIFrame content)
    {
        form?.StopCapture();
        page = content;
        pending ??= ModSettingsPage.Copy(current());
        ModSettings s = pending;
        form = new SettingsForm(s, texts);
        form.Attach(content, report); // first in the list: the list updates only the children inside its frame
        var layout = new GUILayoutGroup(new RectTransform(Vector2.One, content.RectTransform));
        form.Label(layout, "settings.section.keys");
        form.Keys(layout);
        SettingsForm.Spacer(layout);
        form.Label(layout, "settings.section.hud");
        form.Slide(layout, "settings.hud.scale", HudSettings.MinScale, HudSettings.MaxScale, 29, s.Hud.Scale, v => s.Hud.Scale = v);
        form.Slide(layout, "settings.hud.opacity", HudSettings.MinOpacity, 1f, 17, s.Hud.Opacity, v => s.Hud.Opacity = v);
    }

    /// <summary>The menu's Apply: the pending page into the settings file.</summary>
    public void Apply()
    {
        if (pending is { } edited && ModSettingsPage.Differs(edited, current()))
        {
            change(settings => ModSettingsPage.Take(edited, settings));
        }
    }

    /// <summary>The menu's Cancel or Close: the edits go.</summary>
    public void Revert()
    {
        form?.StopCapture();
        (form, pending, page) = (null, null, null);
    }

    /// <summary>
    /// The menu's Reset: the page back to the defaults, pending until Apply. The game also calls this when it reloads mod
    /// settings (after leaving a server): with the page not shown, nothing changes, so no key is ever lost.
    /// </summary>
    public void ResetToDefault()
    {
        if (page is not { } shown)
        {
            return;
        }
        try
        {
            pending = ModSettingsPage.Take(new ModSettings(), ModSettingsPage.Copy(pending ?? current()));
            shown.ClearChildren();
            Build(shown);
            shown.RectTransform.RecalculateChildren(resize: true);
        }
        catch (Exception e)
        {
            report(e);
        }
    }

    // The mod's own file holds the page: the game saves and sends nothing of it.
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
}
