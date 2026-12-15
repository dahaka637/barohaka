using Barotrauma;
using Microsoft.Xna.Framework.Graphics;

namespace Barohaka.Runtime;

/// <summary>Receives the game's fixed update (60 Hz, after the game screen updated).</summary>
internal interface IUpdates
{
    void Update(float deltaTime);
}

/// <summary>Runs right after the game sets the local character's cursor, before weapons read it.</summary>
internal interface ICursorHook
{
    void AfterLocalCursor(Character character);
}

/// <summary>Draws in screen space under the game's character HUD (hotbar, health, item HUDs): marks that belong to the world.</summary>
internal interface IDrawsHud
{
    void DrawHud(SpriteBatch spriteBatch, Camera cam);
}

/// <summary>Draws in screen space over the game's character HUD: screen-edge cues and hints that follow the cursor.</summary>
internal interface IDrawsHudOverlay
{
    void DrawHudOverlay(SpriteBatch spriteBatch, Camera cam);
}

/// <summary>Draws over the sonar display, inside the game's sonar drawing (screen space, the display's batch).</summary>
internal interface IDrawsSonar
{
    /// <summary>Before the game draws the sonar display (the overlay may widen it for that pass).</summary>
    void BeforeDrawSonar(object sonar);

    /// <summary>
    /// Around the navigation terminal's drawing and input, which place the maintain-position mark and read a click by the
    /// sonar's scale: they get the widened view's for that pass.
    /// </summary>
    void BeforeSteering(Barotrauma.Items.Components.Steering steering, bool drawing);

    void AfterSteering();

    void DrawSonar(SpriteBatch spriteBatch, object sonar, Microsoft.Xna.Framework.Rectangle rect);
}

/// <summary>Adds the module's own GUI (game widgets) to the frame's GUI update list.</summary>
internal interface IGuiLayer
{
    void AddToGuiUpdateList();
}

/// <summary>May take the console key (F3) for itself; returns true when it did.</summary>
internal interface IConsoleToggle
{
    bool ConsumeConsoleToggle();
}
