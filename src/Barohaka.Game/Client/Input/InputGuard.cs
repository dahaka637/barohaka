using Barotrauma;

namespace Barohaka.Input;

/// <summary>When Barohaka must ignore the keyboard and mouse: typing, menus, a window without focus.</summary>
internal static class InputGuard
{
    /// <summary>A menu that takes the game's input (pause, settings, console, tab menu, campaign screens) or no focus.</summary>
    public static bool MenuOrUnfocused => GUI.InputBlockingMenuOpen || !GameMain.WindowActive;

    /// <summary>A text box has the keyboard (chat, search fields): keys are text then, mouse buttons are not.</summary>
    public static bool Typing => GUI.KeyboardDispatcher.Subscriber is GUITextBox;

    public static bool Blocked => MenuOrUnfocused || Typing;
}
