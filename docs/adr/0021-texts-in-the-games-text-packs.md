# ADR-0021 — Texts in the game's own text packs

- **Status:** Accepted (2026-12-17). Supersedes the texts half of ADR-0006.
- **Context:** The 2.0.x kept its texts in its own JSON files (`content/lang`), embedded in the assembly, with its own
  language setting and fallback. The game's text packs already do this: they follow the game's language as it changes
  and fall back to English (`TagLString.RetrieveValue`). When two packs hold the same key, the game picks one at random
  (`TagLString`).
- **Decision:**
  - The mod's texts live in `content/texts/<Language>.xml`, one per game language, beside the visor's content texts.
  - Every key carries the prefix `barohaka.`. The client's `Texts` asks the game for `barohaka.<key>`, once per key,
    and shows the key itself when no pack has it.
  - `tools/texts/convert.py` brought the public edition's 109 keys over once.
  - Tests check the packs: every game language, every key in each, the same placeholders as English, every key the
    code cites.
- **Alternatives:** keeping the JSON files. Rejected: they duplicated what the game does, language switching included.
- **Consequences:** a translator edits one XML per language, as for the game. The mod has no language setting of its own.
