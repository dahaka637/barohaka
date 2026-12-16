# 06 — Testing strategy

> **Normative.** Four levels; each catches what the one below cannot.

## 1. Levels

| Level | Where | Runs | Catches |
|---|---|---|---|
| Unit | `tests/Barohaka.Tests` | `./barohaka test` | Core rules: flight, solver, controller, lock, settings, texts, resilience, architecture |
| Installer | `tests/Barohaka.InstallerTests` | `./barohaka test` | Baseline, stage, install, update after a Steam update, refusal over foreign changes and stale stages, restore — in a temporary fake game folder with generated assemblies |
| Game | `tests/Barohaka.GameTests` | `./barohaka stage` | Built mod against the pristine game: link check, hook and binding targets, injected loader IL (executed) |
| Smoke | `tools/smoke.sh` | `./barohaka smoke server|client` | Real start-up in the installed game: loader, link check, runtime start |
| Scenario | `tests/Barohaka.Scenarios`, `tools/scenario.sh` | `./barohaka scenario` | A real singleplayer round driven by script: aim tracking error and hits, settings tab, free camera, F3 spawn, sonar overlay, handheld prediction, per-module cost, screenshots |
| Multiplayer scenario | `tests/Barohaka.Scenarios.Server` + the client harness, `tools/scenario-mp.sh` | `./barohaka scenario-mp` | A local dedicated server and the client joined over Lidgren: the server seats the client and spawns creatures; the client locks and fires through its normal input; the server reports its own shots and kills |
| In-game | §4 scenarios | by hand | Feel, multiplayer |

## 2. What the suites guarantee

- The solver's round, flown by the game-exact integrator, passes within 5 cm of a moving target (400 random cases).
- `StraightFlight` equals the integrator tick for tick; out-of-range answers cost one profile walk.
- The controller never overshoots and tracks without lag on both vanilla springs, including the one-tick delay.
- Lock rules: the key toggles the mode, nearest acquire, automatic clear-advantage switch, release by pulling away, loss;
  without a shot the target is kept 0.25 s, then dropped, and the barrel is left to the player's cursor.
- Settings survive garbage; translations are complete.
- The patched loader starts the mod when present and reports, without crashing, when absent. (This test caught a stack
  imbalance in the first emitted loader that would have corrupted memory on a failed start.)

## 3. Scenario harness

`tools/scenario.sh` builds `tests/Barohaka.Scenarios`, backs up `config_player.xml` and Barohaka's settings, and starts the
client with `BAROHAKA_HARNESS` naming the harness (the runtime's only test seam: `Diagnostics/TestHarness`, inert without
the variable). The harness quick-starts a singleplayer round (Humpback, fixed seed), powers the reactor, sits at a
periscope, spawns crawlers in front of the turret, moves the OS cursor onto the nearest one and locks, records the
barrel-vs-solution error for 8 s (and which body part the weak-point rule chose), fires through the player's shoot input
until the target dies, loads the turret's harpoons and fires one into open water — following the real harpoon every
physics step against the flight model with and without the rope — spawns a hammerhead and compares the weak-point
probe's armor factors with the game's own `Character.DamageLimb` for every limb from four directions, toggles the free
camera,
opens the F3 catalogue and spawns a bandage, sits at the sonar, then writes `build/scenario/report.json` and screenshots
and quits. Unattended-run pitfalls it handles: the post-load "press any key" screen (otherwise `GameScreen.Update` never
runs), pause on focus loss, an auto-opened console, and `SettingsMenu.Close` throwing when the game runs without Steam.
The harness runs once per frame (about 190 a second here), not once per physics step: anything compared against physics
is stepped by the game's fixed clock (`Timing.TotalTime / Timing.Step`), and a flying item's position is read from its
body (`Item.WorldPosition` lags a step).

The handheld stage stuns a crawler across the room and solves the harpoon gun's shot twice: dry, then with the room
flooded (the round then flies the underwater model, rope included). In the firing stage, a locked target that stays
unreachable for 2 s (against the hull, outside the arc) is swapped for the nearest shootable one, as a player would.

Every vanilla turret type runs through `BAROHAKA_SCENARIO_SUB=<sub> BAROHAKA_SCENARIO_TURRET=<turret> ./barohaka
scenario`: Humpback coilgun, Remora doublecoilgun, Camel chaingun, Berilia flakcannon, Barsuk pulselaser (2026-12-14: all
PASS, steady tracking medians 0.004–0.006 rad, pulse laser 0.0007). A profile's turret is loaded with its standard
ammunition when it starts the round empty. `BAROHAKA_SCENARIO_SUB=Barsuk BAROHAKA_SCENARIO_TURRET=pulselaser ./barohaka scenario` runs the hitscan turret: the
harness loads the pulse laser's empty loader, and the lead comes from the bolt's definition (the box makes the bolt only
on the trigger). Every run also spawns one of each round type and compares the template read from the item definition
with the one read from the live item.

`BAROHAKA_SCENARIO_CRUISE=4 ./barohaka scenario` keeps the submarine cruising at 4 m/s from the spawn to the end of
firing (PASS: first-shot kill, median 0.007 rad; rounds at the 60.8 m/s cap do not inherit the carrier's speed, and the
lead accounts for it). At 8 m/s the crawlers are left behind or out of the arc and the reinforcements spawn behind the
level's rock, so that run measures the level, not the lock.

`./barohaka scenario 300 0` runs the low-skill gunner profile: the player's weapons skill is set to 0 before seating, so
the turret's spring is the softest and slowest the game has. `./barohaka scenario 300 "" 300` widens the turret's arc to
300° around its centre (over 180°, where the controller must not take the short way through the dead zone).

### Multiplayer

`tools/scenario-mp.sh` starts the installed dedicated server with the server harness, then the client with
`-connect <name> 127.0.0.1:27125` (the game only reads `-connect` as the first argument). The server harness selects
sandbox and the Humpback, starts the round, seats the client's character at a periscope — the selection reaches the
client through the game's own position updates — powers the reactor and spawns crawlers. The client harness locks and
fires; the server counts its turret's launches and the creatures killed. First run (2026-12-14, ping 166 ms on the same
machine): the server's single railgun shot killed the locked crawler; steady tracking error 0.005–0.011 rad, larger only
while the crawler crossed the arc limit.

### Verdicts

`tools/check_report.py` turns each report into PASS/FAIL and the scripts exit non-zero on any failure: a stage failure,
a module that failed or is disabled, a module over its mean budget (0.15 ms), steady tracking error over 0.02 rad
(singleplayer) or 0.04 rad (multiplayer), neither a kill nor three confirmed hits (a scattering gun like the chaingun may
not kill in 12 s; rounds fired and hits are reported for every profile), and the scenario-specific expectations (settings tab present, camera
restored, catalogue spawn, zoom restored, handheld solution dry, flooded and hitscan, a weak-point evaluation, the probe
agreeing with `DamageLimb` with direction-dependent armor exercised, the harpoon flight (60+ ticks) within 0.25 m of the
model and the rope's pull visible in it (0.5 m or more); in multiplayer, the far creature frozen before the camera,
live after it only when entitled). Tracking error counts only after 0.5 s of uninterrupted tracking and once the barrel
has caught up with the lead in that stretch, so the barrel swinging at top speed after a target re-enters the arc is not
mistaken for a tracking fault.

## 4. Smoke

`tools/smoke.sh` backs up `config_player.xml` and `serversettings.xml`, starts the server (private, random password,
ports 27125/27126) or the client, waits for `[Barohaka] [<side>] ready` (or a failure line), stops the process and
restores the configuration. A smoke run without the `[compat] built for` line fails review.

## 5. In-game scenarios

| ID | Scenario | Expected |
|---|---|---|
| S-A1 | Operate a coilgun, monster approaching | brackets and lead ring; ring stays on the monster's future position |
| S-A2 | Mouse4 near the monster | amber lock, brackets contract; barrel swings without overshoot and tracks; dot appears when on target |
| S-A3 | Fire while locked | rounds meet the monster; repeat at low skill (bot gunner skill) — still no overshoot |
| S-A4 | Monster behind rock | × at the lead point and "Blocked"; "NO SHOT", the target dropped after 0.25 s and the barrel back on the player's cursor |
| S-A5 | Mouse4 again / cursor clearly nearer another monster / pull the mouse away | mode off / switch on its own / target let go |
| S-A6 | Special only: join a vanilla server as client, repeat S-A2/S-A3 | identical behaviour, server barrel follows |
| S-G1 | Special: Settings → Barohaka tab. Public: Settings → Mod Settings → Barohaka, and F4 | Special: every option; Public: the keys and the marks' size and opacity, the rest on F4. Apply saves, Cancel discards |
| S-G2 | `barohaka` in the console (client without admin) | status and timings listed |
| S-G3 | Special only: Hud.Diagnostics on | timing overlay top-right; aim mean under 0.15 ms with 10 contacts |

The scripts keep only the last run's reports (`build/scenario/report.json`, `build/scenario-mp/`); results worth
keeping are quoted with their date in §3.
