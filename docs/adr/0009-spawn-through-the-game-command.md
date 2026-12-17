# ADR-0009 — Spawn through the game's own command and permissions

- **Status:** Moved to Dahaka Utilities with the special edition (ADR-0019, 2026-12-17).
- **Context:** The spawn menu must work for the host and must never become a backdoor on servers with friends. A custom
  network protocol needs Barohaka on the server, a handshake (a vanilla peer logs unknown plugin packets as errors) and its
  own permission model.
- **Decision:** In multiplayer the menu sends the game's `spawnitem <identifier> inventory|cursor <amount>` console command
  (`GameClient.SendConsoleCommand`, which carries the cursor position). The server — vanilla or not — authorises it with
  its own console permissions; the client checks `HasConsoleCommandPermission` first only to explain a refusal. In
  singleplayer the game's spawn queue is used directly, without enabling cheats.
- **Alternatives:** custom protocol with a Barohaka server handler (more code, needs Barohaka on the host, duplicates the
  permission model).
- **Consequences:** (+) works on any server where the player may spawn; (+) no new attack surface; (−) the result of a
  multiplayer request is reported by the game's console, not by the menu.
