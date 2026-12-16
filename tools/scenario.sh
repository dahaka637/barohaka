#!/usr/bin/env bash
# Runs the scripted in-game aim scenario (tests/Barohaka.Scenarios) in the installed client and prints its JSON report.
# The game configuration and Barohaka's settings file are backed up and restored.
# Usage: tools/scenario.sh [seconds] [weapons skill, e.g. 0 for the low-skill gunner] [turret arc in degrees, e.g. 300]
set -euo pipefail
limit="${1:-300}"
skill="${2:-}"
arc="${3:-}"
root="$(cd "$(dirname "$0")/.." && pwd)"
game="$(cd "$root/../.." && pwd)"
work="$root/build/scenario"
settings="$HOME/.local/share/Daedalic Entertainment GmbH/Barotrauma/ModData/Barohaka/settings.json"

if pgrep -x Barotrauma >/dev/null || pgrep -x DedicatedServer >/dev/null; then
  echo "error: close Barotrauma and any dedicated server first" >&2
  exit 1
fi
# The mod list's copy runs instead of the installed one under test (docs/adr/0014): it must be off in the mod list.
# Any Barohaka package (the local one, a Workshop subscription): the game names each enabled package in a comment.
if grep -qE '<!--Barohaka-->|LocalMods/BarohakaMod/filelist.xml' "$game/config_player.xml"; then
  echo "error: Barohaka is enabled in the game's mod list; disable it there first (the installed copy under test stays off otherwise)" >&2
  exit 1
fi
rm -rf "$work"; mkdir -p "$work"
if ! dotnet build "$root/tests/Barohaka.Scenarios" -c Release --nologo -v quiet; then echo "error: the harness does not build" >&2; exit 1; fi
cp -p "$game/config_player.xml" "$work/config_player.xml.bak"
[[ -f "$settings" ]] && cp -p "$settings" "$work/settings.json.bak"
pid=""
restore() {
  if [[ -n "$pid" ]]; then kill "$pid" 2>/dev/null || true; wait "$pid" 2>/dev/null || true; fi
  cp -p "$work/config_player.xml.bak" "$game/config_player.xml"
  if [[ -f "$work/settings.json.bak" ]]; then cp -p "$work/settings.json.bak" "$settings"; fi
}
trap restore EXIT

cd "$game"
BAROHAKA_HARNESS="$root/build/Scenarios/Barohaka.Scenarios.dll" BAROHAKA_SCENARIO_REPORT="$work/report.json" \
  BAROHAKA_SCENARIO_SKILL="$skill" BAROHAKA_SCENARIO_ARC="$arc" ./Barotrauma -skipintro </dev/null >"$work/output.log" 2>&1 &
pid=$!
timeout "$limit" bash -c "while kill -0 $pid 2>/dev/null && [[ ! -f '$work/report.json' ]]; do timeout 1 tail -f /dev/null || true; done" || echo "timeout after ${limit}s"
grep -E '\[Barohaka\]' "$work/output.log" | head -40 || true
if [[ -f "$work/report.json" ]]; then cat "$work/report.json"; echo; else echo "no report"; fi
python3 -I "$root/tools/check_report.py" sp "$work/report.json"
