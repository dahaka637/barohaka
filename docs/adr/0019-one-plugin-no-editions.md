# ADR-0019 — One way in: the mod list's plugin; no editions

- **Status:** Accepted (2026-12-17). Supersedes ADR-0001 and ADR-0015, amends ADR-0013.
- **Context:** The 2.0.x reached the game two ways: a loader the installer patched into the game's assemblies, and the
  mod list's plugin. It came in two editions: the public mod, and the owner's special build with the free camera, the
  spawn menu, traitor intel and test tools. The two editions needed `#if` blocks, runtime edition checks and a
  hand-over between copies. The owner decided the special parts become a separate mod in the future (Dahaka Utilities).
- **Decision:**
  1. Barohaka is the mod-list package alone. Each assembly has one `IBarotraumaPlugin` (`Client/Platform/ClientPlugin`,
     `Server/Platform/ServerPlugin`), and nothing changes the game's files.
  2. The client and the server are told apart by folder (`Shared/`, `Client/`, `Server/`), never by `#if`; an
     architecture test enforces it.
  3. The special edition's code, its decisions (0009-0012) and the installer went to `LocalMods/DahakaUtilities`.
  4. The game's services (Harmony, hooks, console, network) are asked of the game by the mod's own assembly
     (`Shared/Platform/Services`).
- **Alternatives:** keeping the editions behind a build switch. Rejected: two products in one tree was where most of
  the 2.0.x's complexity came from.
- **Consequences:** about 6 000 lines fewer. Developing the mod needs it enabled in the mod list, as any player has
  it. The game's own unload disposes the plugin and takes back the Harmony patches.
