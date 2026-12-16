using Barohaka.Aim;
using Barohaka.Core.Diagnostics;
using Barohaka.Rendering;
using Barohaka.Settings;

namespace Barohaka.Runtime;

/// <summary>What every client module may use: settings, the profiler and shared rendering caches. Owned by the runtime.</summary>
internal sealed class ClientContext(SettingsStore settings, SectionProfiler profiler, Action<Module, Exception> reportFailure)
{
    /// <summary>Reports a failure that happened inside a module but outside the host's calls (widget callbacks).</summary>
    public void ReportFailure(Module module, Exception exception) => reportFailure(module, exception);

    public SettingsStore Settings { get; } = settings;

    public SectionProfiler Profiler { get; } = profiler;

    public TextCache TextCache { get; } = new();

    /// <summary>The visor's labels on the world laid out this frame, so none covers another (<see cref="Callouts"/>); cleared before the HUD is drawn.</summary>
    public Barohaka.Core.Geometry.LabelBoard Labels { get; } = new();

    /// <summary>Who is hostile, shared so the aim, map and sonar never disagree.</summary>
    public Hostility Hostility { get; } = new(new AimLog(System.IO.Path.GetDirectoryName(settings.Path)!, "hostility"));

    /// <summary>
    /// True while the vision may run: the Barohaka headset is worn, or not required (docs/adr/0014). Set by the runtime
    /// every tick.
    /// </summary>
    public bool VisionAllowed { get; set; } = true;

    /// <summary>True while the free camera is on: aim input is suspended and the map follows the camera.</summary>
    public bool FreeCameraActive { get; set; }

    /// <summary>
    /// Where the tactical picture is collected around, the same for every module that refreshes it (else whoever refreshed
    /// first would win, and the map would flicker between two places): the free camera, else the operated weapon's pivot,
    /// else the player. Set by the runtime every tick.
    /// </summary>
    public Microsoft.Xna.Framework.Vector2 SceneFocus { get; set; }

    /// <summary>World position the free camera looks at (meaningful while active).</summary>
    public Microsoft.Xna.Framework.Vector2 FreeCameraPosition { get; set; }

    /// <summary>The camera's zoom-out limit, shared by the turret zoom and the free camera.</summary>
    public ZoomLimit ZoomLimit { get; } = new();

    /// <summary>The operated turret's predicted flight and focus, from the aim to the fire-control map.</summary>
    public FireControlPicture FireControl { get; } = new();

    /// <summary>The tactical picture shared by the map and the sonar overlay.</summary>
    public Tactical.TacticalScene Scene => scene ??= new(Hostility);

    private Tactical.TacticalScene? scene;

    /// <summary>Who the visor marks beyond what is seen (rebels, traitors); filled while smart vision is on.</summary>
    public Intel.Briefing Briefing { get; } = new();
}
