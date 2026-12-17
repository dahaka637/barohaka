# ADR-0022 — Relations and creatures' intent decided from the game's facts, where the game decides

- **Status:** Accepted (2026-12-17). Supersedes the 2.0.x's client-side hostility (its `Hostility` and `Blows`).
- **Context:** The 2.0.x guessed on the client who was hostile. It watched NPCs aim, the rounds of other submarines and
  every status effect (a patch on `StatusEffect.Apply`), because the game's own hostility lives where the AI runs: the
  server, or alone the player's own game (`AICharacter`, client:104). There the game knows, in 1.15.40.0:
  - its own verdict, `HumanAIController.IsFriendly(npc, player)`: teams, the teams an NPC holds hostile, factions,
    husks, whom it attacks;
  - each NPC's combat objective, with its enemy and mode;
  - each creature's AI state and target;
  - each confirmed blow: `Character.OnAttacked`, called after the friendly-fire filter.
  The game does not react to being aimed at; the 2.0.x's "provoked by aim" was the mod's own invention. A client
  receives other characters' positions only within the game's relevance rule (`GameServer.ClientWriteIngame`).
- **Decision:**
  1. The rules are pure, in the core (`RelationRules`, `SubmarineRules`, `GrudgeBook`). Someone whose combat objective
     targets the player (attack, defence, arrest) is hostile, one running away is not. A grudge between allies from
     confirmed blows turns even the own team: a blow with a weapon in hand is certain, a turret's round or a blast with
     nothing in hand only presumed (`BlowRules`), so one stray hit is forgiven. Otherwise the game's verdict decides, and the own team, pets and the
     escorted are friendly. Submarines follow the game's turrets: places are never a side.
  2. `Shared/Authority` reads those facts in code both sides compile. On the server, four times a second, it sends each
     client its whole snapshot, and only when it changed. The snapshot holds every character the game sends that client
     (the copied relevance rule, checked against the game's IL by a test), with relation, reasons and, for a creature,
     its state and target as a category, never anyone's identity; and every submarine. Alone, the same authority runs
     in the player's own game. A client whose round starts after the server sent its snapshot asks for it again.
     A submarine's verdict counts only crew the game sends that client.
  3. The client's `RelationsView` answers every feature. A contact not in the current snapshot reads as the teams say,
     marked provisional, never as an old verdict. Every change went to the journal with its reasons until the 3.0.0 release (ADR-0020).
- **Alternatives:** keeping the client's guesses (the most expensive hook, false hostility from aims and stray rounds);
  sending the server's facts raw (more data, and the rules then live on both sides).
- **Consequences:** a verdict arrives up to 0.25 s plus the ping after the game changes its mind, acceptable for
  relations. The aim and the drawing stay on the client. No patch on the game's status effects or damage.
