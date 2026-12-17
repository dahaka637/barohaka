using Barohaka.Client.Platform;
using Barohaka.Client.Presentation;
using Barohaka.Core.Runtime;
using Barohaka.Core.Settings;
using Barotrauma;

namespace Barohaka.Client.Features.Visor;

/// <summary>
/// The Barohaka visor (docs/adr/0014): the vision's features run only while it is worn (the runtime's gate). Runs
/// without it, to say what is missing: the vision's key or the menu's, pressed with a living character and no visor on,
/// gets a short note.
/// </summary>
internal sealed class VisorFeature : Feature, ITicked
{
    public override string Name => "visor";

    public override bool IsWanted(ModSettings settings) => true;

    public void Tick(ClientContext context, float deltaTime)
    {
        if (context.VisorOn || Character.Controlled is not { IsDead: false } || Screen.Selected != GameMain.GameScreen
            || !(context.Keys.Pressed(KeyBindings.Sight) || context.Keys.Pressed(KeyBindings.Menu)))
        {
            return;
        }
        GUI.AddMessage(context.Texts.Get("visor.needed"), Theme.Visor);
    }
}
