using Barotrauma;

namespace Barohaka.Input;

/// <summary>When Barohaka must ignore the keyboard and mouse: typing, menus, one of its own windows open, a window without focus.</summary>
internal static class InputGuard
{
    private static object? window;

    /// <summary>
    /// The mod's window that has the keys now (the spawn menu, the quick options), one at a time: the other keys wait
    /// while it is open, and Escape is its own, never the pause menu's. Only in a round: a window left open when the
    /// round ends (the server ended it) is closed by its module only in the next one, and must not take Escape in the lobby.
    /// </summary>
    public static object? Window
    {
        get => Screen.Selected == GameMain.GameScreen ? window : null;
        set => window = value;
    }

    /// <summary>A menu that takes the game's input (pause, settings, console, tab menu, campaign screens) or no focus.</summary>
    public static bool MenuOrUnfocused => GUI.InputBlockingMenuOpen || !GameMain.WindowActive;

    /// <summary>A text box has the keyboard (chat, search fields): keys are text then, mouse buttons are not.</summary>
    public static bool Typing => GUI.KeyboardDispatcher.Subscriber is GUITextBox;

    public static bool Blocked => MenuOrUnfocused || Typing || Window is not null;
}
