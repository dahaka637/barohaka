# ADR-0020 — The journal: one diary, validated by normal play

- **Status:** Accepted (2026-12-17). Supersedes ADR-0008.
- **Context:** The owner does not launch the game for tests, and the scripted in-game scenarios (ADR-0008) need the
  game launched. The 2.0.x wrote several logs by subject (aim, hostility, throw), with wall-clock stamps and dumps on
  every key. Validation now comes from the owner's normal play and from tests against recorded data.
- **Decision:** one journal per side, in `ModData/Barohaka/journal/` (client) and `journal-server/` (server):
  - JSON lines `{"t": game time, "k": kind, "a": area, "m": message}`, with a session header (game and mod versions);
  - buffered, written at most every 2 s and on round change and unload;
  - rotated at 2 MB, keeping three files;
  - on by default.
  The log writes every line to the journal too. Features write their events (lock won, lost and why; guide changes
  with their costs; round lines), and from F4 on a timing summary per feature. `Core/Diagnostics/Journal` is tested
  without the game.
- **Alternatives:** keeping the logs by subject. Rejected: three formats and no shared clock.
- **Consequences:** the journal of a normal session is what replay tests are built from. A failing disk turns the
  journal off for the session; the game goes on.
- **Later (3.0.0 release):** the journal keeps only what support needs (versions, rounds, features on and off, errors,
  breakers, forgiven grudges). The development diagnostics (lock summaries and traces, suggestion costs, relation
  changes, vision passes, throws, the bots' engagements and costs, per-minute timings) were removed in one commit, to be
  reverted when an investigation needs them again.
