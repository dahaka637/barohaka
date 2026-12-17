using Barotrauma;

namespace Barohaka.Client.Platform.Input;

/// <summary>When the mod must ignore the keyboard and mouse: a menu taking the game's input, a window without focus, typing.</summary>
internal static class InputGuard
{
    /// <summary>A menu that takes the game's input (pause, settings, console, tab menu, campaign screens) or no focus.</summary>
    public static bool MenuOrUnfocused => GUI.InputBlockingMenuOpen || !GameMain.WindowActive;

    /// <summary>A text box has the keyboard (chat, search fields): keys are text then, mouse buttons are not.</summary>
    public static bool Typing => GUI.KeyboardDispatcher.Subscriber is GUITextBox;

    /// <summary>In a round, on the game's own screen.</summary>
    public static bool InGame => Screen.Selected == GameMain.GameScreen;
}
