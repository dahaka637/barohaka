# ADR-0011 — Own console commands for the F3 menu

- **Status:** Accepted (0.4.46; loadouts 0.4.52). Supersedes [ADR-0009](0009-spawn-through-the-game-command.md).
- **Context:** The game's `spawnitem` is a cheat: a server refuses it until `enablecheats`, which also ends Steam
  achievements for the session, so the menu did nothing on a normal server. A loadout is a whole item tree, too large
  for one game command's arguments and too many items for one request per item (the server accepts at most 50 console
  commands in 5 s from a client).
- **Decision:** Barohaka's server registers console commands of its own in the game's console: `f3spawn "identifier"
  inventory|cursor amount ticket` and `f3loadout ticket payload` (the item tree, depth first, in Base64, one argument;
  limits on depth, entries, items and stack sizes, checked again on the server; 3 s between two loadouts of a player).
  The game's own dispatch authorises them: the owner, or a player granted the command with `givecommandperm`. The
  server answers in the requester's console with `[F3] ticket …` or `[F3L] ticket …`; the ticket tells the answer apart
  from older lines. Singleplayer does the same work directly, without cheats.
- **Alternatives:** the game's `spawnitem` (refused without cheats, ends achievements); a custom network protocol (a
  vanilla peer logs unknown packets, needs its own handshake and permissions).
- **Consequences:** (+) works without cheats, under the game's permission model; (+) one command per loadout;
  (−) needs Barohaka on the server; on a vanilla server the menu says the server did not answer.
