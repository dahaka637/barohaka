# ADR-0012 — The server tells its owner what only it knows

- **Status:** Accepted (traitors 0.4.53). The blows between allies it also carried for a while are withdrawn: every
  feature but the free camera's surroundings and the traitors must work on the client alone, so melee is presumed
  there (`Aim/Hostility`), the same on every server.
- **Context:** Smart vision marks what the client already has: everything it shows is data the game sends every
  player. Two things the player asked for are not: who the round's traitors are (the server picks them and tells only
  the traitor), and blows dealt in melee (resolved on the server alone, so a client cannot see who struck whom).
- **Decision:** A server running Barohaka sends these to its owner and to players granted the `f3intel` command, and to
  nobody else: `[F3I] round ids` when it picks the traitors (and again when such a client asks once a round). Lines
  carry the level's key and are read only in the level they arrived in. Everything else stays client-only and works
  against a vanilla server.
- **Alternatives:** guessing traitors from behaviour (unreliable); none (the feature is not possible otherwise).
- **Consequences:** (+) the host gets the information on their own server; (−) it is an advantage over the other
  players of that server, decided by whoever runs it; traitor intel is the special edition's alone, so the published
  mod has none (ADR-0015); (−) needs Barohaka on the server.
