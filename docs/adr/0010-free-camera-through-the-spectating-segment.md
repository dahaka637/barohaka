# ADR-0010 — Free camera relevance through the game's spectating segment

- **Status:** Moved to Dahaka Utilities with the special edition (ADR-0019, 2026-12-17).
- **Context:** A server streams characters only near each client's character (and simulates only those near some player).
  A free camera far from the character shows frozen creatures. A custom protocol would need a handshake, because a vanilla
  peer logs unknown plugin packets as errors.
- **Decision:** While the free camera is on, the client writes the game's own `SpectatingPos` segment with the camera
  position (`Camera.ClientWrite` postfix; the game sends it only for dead players). The game's server stores it in
  `Client.spectatePos` but its getter hides it while the character lives, so a **vanilla server ignores it**. A Barohaka
  server timestamps it (setter postfix) and, for the owner and clients with console permission, while fresh (< 1 s):
  keeps characters near it simulated (`Character.GetDistanceSqrToClosestPlayer` postfix) and streams them to that client
  (`GameServer.ClientWriteIngame` postfix mirroring the game's own relevance loop and update intervals).
- **Alternatives:** custom packets with a handshake (more surface, errors on vanilla peers); setting `SpectatePos` for
  living players (would stop streaming the character's own surroundings).
- **Consequences:** (+) no new message type, no error on vanilla servers; (+) only trusted clients gain the wider view;
  (−) server-side cost grows with entitled cameras (one extra pass over characters per entitled client per write).
- **Verified:** multiplayer scenario — a crawler 350 m from the character was frozen on the client, became live and moving
  once the camera was there, and was disabled again after the camera was turned off.
