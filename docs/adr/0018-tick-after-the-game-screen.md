# ADR-0018 — The mod's tick stays after the game screen's update

- **Status:** Accepted (2026-12-17).
- **Context:** The 3.0 rewrite prefers the game's official plugin hooks to Harmony patches. The game offers a
  post-update hook (`PluginOnPostUpdateDelegate`). Where each runs in `GameMain.Update` (1.15.40.0, `GameMain.cs:771-806`):
  - `Screen.Selected.Update` runs only while the game is not paused. The 2.0.x's tick is a postfix of
    `GameScreen.Update`, so it runs right after the characters, physics and the aim input. It runs before `Client.Update`
    (which applies what the server sent) and before `GUI.Update`.
  - The official hook runs after `Client.Update`, `GUI.Update`, the coroutines and the sound. It also runs paused, in
    the menus and in the editors.
  - The aim's lead compensation (one tick of command delay, the network round trip) was measured and tuned against the
    tick at the first point.
- **Decision:** the tick stays a postfix of `GameScreen.Update(double)`
  (`Client/Platform/Hooks/TickHook.cs`, its target checked by a game test). Round changes use the official
  `PluginRoundStartedDelegate` and `PluginRoundEndedDelegate`.
- **Alternatives:** the official post-update hook, guarded against pause and other screens. Rejected: the aim would
  read the network's state one step later than it was tuned for, a change that only play could reveal.
- **Consequences:** one Harmony patch carries the tick. If the game moves `GameScreen.Update`, the start-up check
  names it and the mod stays off.
