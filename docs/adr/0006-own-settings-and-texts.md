# ADR-0006 — Own settings file and text files

- **Status:** Accepted (2026-12-14). Amended by ADR-0015: one settings file per edition; the public edition shows its
  options in the game's Mod settings and on F4, and the language follows the game's.
- **Context:** The legacy mod added fields to `GameSettings.Config` through IL so its switches could live in the game's
  config file. `GameSettings.SaveCurrentConfig` rebuilds that file from scratch, and the game's text packs need content
  packages.
- **Decision:** Settings are a versioned JSON file in `ModData/Barohaka` (`SettingsCodec`, normalised on read, unreadable
  files moved aside). Texts are flat JSON per language embedded in the assembly (`Localizer`, fallback to English).
  Every option lives in a Barohaka tab added to the game's settings menu (postfix on its constructor), built with the
  menu's own widget helpers so it looks native, edited on a copy and honouring Apply/Cancel.
- **Consequences:** (+) no game data written; (+) translations need no code; (−) Barohaka's switches are not part of the
  game's config export.
