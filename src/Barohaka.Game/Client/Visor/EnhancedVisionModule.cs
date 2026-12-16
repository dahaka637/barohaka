using Barohaka.Core.Settings;
using Barohaka.Runtime;
using Barotrauma;

namespace Barohaka.Visor;

/// <summary>
/// Enhanced vision on the player's side (docs/adr/0016). Alone, the game decides every hit and this is its authority:
/// every tick the buff goes to the controlled character while the rule holds, and away from everyone else
/// (<see cref="EnhancedVision"/>). In multiplayer the server decides (<c>EnhancedVisionAuthority</c>): this reports the
/// special vision to it, on every change and again for each new character, and the server's health updates bring the
/// buff here (the health bar's icon, the game's crosshair and the aim's spread read it from the character like any
/// other). The special vision is on while the vision runs (<paramref name="visionLive"/>: its module on, not paused by its
/// breaker) in smart vision, not merely while the setting says so. Always running, not behind the visor's gate: taking
/// the visor off must take the buff away too.
/// </summary>
internal sealed class EnhancedVisionModule(ClientContext context, Func<bool> visionLive) : Module, IUpdates
{
    private bool? reported;
    private Character? reportedFor;

    public override string Name => "enhancedvision";

    public override bool IsWanted(BarohakaSettings settings) => true;

    public void Update(float deltaTime)
    {
        bool sight = context.Settings.Current.Camera.Sight == SightMode.NightVision && visionLive();
        if (GameMain.NetworkMember is null)
        {
            Character? me = Character.Controlled;
            foreach (Character character in Character.CharacterList)
            {
                EnhancedVision.Reconcile(character, character == me && EnhancedVision.Holds(character, sight));
            }
            return;
        }
        Report(sight);
    }

    /// <summary>Tells the server the special vision when it changed, or when the player has a new character (a new round, a respawn).</summary>
    private void Report(bool sight)
    {
        if (Character.Controlled != reportedFor)
        {
            reportedFor = Character.Controlled;
            reported = null;
        }
        if (reported == sight || GameMain.Client is null || PluginNet.Network is not { } network)
        {
            return;
        }
        network.Send(PluginNet.Header.Sight, new SightMessage { On = sight });
        reported = sight;
    }

    protected internal override void OnRoundChanged() => reported = null;

    protected internal override void OnDisable()
    {
        if (GameMain.NetworkMember is null)
        {
            // Alone this gave it: nothing it gave outlives it.
            foreach (Character character in Character.CharacterList)
            {
                EnhancedVision.Reconcile(character, on: false);
            }
        }
        else if (reported == true)
        {
            Report(false);
        }
        reported = null;
        reportedFor = null;
    }
}
