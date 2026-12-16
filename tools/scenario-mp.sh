#!/usr/bin/env bash
# Multiplayer scenario: a local dedicated server (with its harness) and the client (with its harness) joined over the
# network. The client locks and fires through the game's normal input; the server reports what its turret did.
# Configuration files are backed up and restored. Usage: tools/scenario-mp.sh [seconds] [entitle: 1|0]
# With entitle=0 the server does not give the client console permission: the free camera must gain nothing.
set -euo pipefail
limit="${1:-420}"
entitle="${2:-1}"
root="$(cd "$(dirname "$0")/.." && pwd)"
game="$(cd "$root/../.." && pwd)"
work="$root/build/scenario-mp"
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
for project in Barohaka.Scenarios Barohaka.Scenarios.Server; do
  if ! dotnet build "$root/tests/$project" -c Release --nologo -v quiet; then echo "error: $project does not build" >&2; exit 1; fi
done
cp -p "$game/config_player.xml" "$work/config_player.xml.bak"
cp -p "$game/serversettings.xml" "$work/serversettings.xml.bak"
[[ -f "$settings" ]] && cp -p "$settings" "$work/settings.json.bak"
# The server may write these (permissions, bans, karma, recent servers): kept and put back exactly.
serverdata=(clientpermissions.xml bannedplayers.xml karmasettings.xml recentservers.xml)
mkdir -p "$work/data"
for f in "${serverdata[@]}"; do [[ -f "$game/Data/$f" ]] && cp -p "$game/Data/$f" "$work/data/$f"; done
server=""; client=""
restore() {
  for pid in $client $server; do kill "$pid" 2>/dev/null || true; wait "$pid" 2>/dev/null || true; done
  cp -p "$work/config_player.xml.bak" "$game/config_player.xml"
  cp -p "$work/serversettings.xml.bak" "$game/serversettings.xml"
  if [[ -f "$work/settings.json.bak" ]]; then cp -p "$work/settings.json.bak" "$settings"; fi
  for f in "${serverdata[@]}"; do [[ -f "$work/data/$f" ]] && cp -p "$work/data/$f" "$game/Data/$f"; done
}
trap restore EXIT

cd "$game"
BAROHAKA_HARNESS="$root/build/ScenariosServer/Barohaka.Scenarios.Server.dll" BAROHAKA_SERVER_REPORT="$work/server.json" BAROHAKA_SCENARIO_ENTITLE="$entitle" \
  ./DedicatedServer -public false -upnp false -name BarohakaE2E -port 27125 -queryport 27126 </dev/null >"$work/server.log" 2>&1 &
server=$!
timeout 120 bash -c "tail -n +1 -F '$work/server.log' 2>/dev/null | grep -m1 -E 'Server started|Listening|\[Barohaka\] \[harness\] server harness started'" >/dev/null || echo "server start not confirmed"
BAROHAKA_HARNESS="$root/build/Scenarios/Barohaka.Scenarios.dll" BAROHAKA_SCENARIO_MODE=mp BAROHAKA_SCENARIO_REPORT="$work/client.json" \
  ./Barotrauma -connect BarohakaE2E 127.0.0.1:27125 -username Barohaka -skipintro </dev/null >"$work/client.log" 2>&1 &
client=$!
timeout "$limit" bash -c "while kill -0 $client 2>/dev/null && [[ ! -f '$work/client.json' ]]; do timeout 1 tail -f /dev/null || true; done" || echo "timeout after ${limit}s"
timeout 60 bash -c "while [[ ! -f '$work/server.json' ]]; do timeout 1 tail -f /dev/null || true; done" || echo "no server report"
grep -hE '\[Barohaka\]' "$work/server.log" "$work/client.log" | head -30 || true
for f in client server; do echo "== $f"; if [[ -f "$work/$f.json" ]]; then cat "$work/$f.json"; echo; else echo "no $f report"; fi; done
verdict=0
python3 -I "$root/tools/check_report.py" mp-client "$work/client.json" || verdict=1
python3 -I "$root/tools/check_report.py" mp-server "$work/server.json" || verdict=1
if [[ "$entitle" == 1 ]]; then
  python3 -I - "$work/client.json" <<'PY' || verdict=1
import json, sys
camera = json.load(open(sys.argv[1], encoding="utf-8-sig")).get("remoteCamera") or {}
ok = camera.get("enabledAfter") is True
print(("PASS" if ok else "FAIL") + ": entitled free camera brings the far creature in")
sys.exit(0 if ok else 1)
PY
else
  python3 -I - "$work/client.json" <<'PY' || verdict=1
import json, sys
camera = json.load(open(sys.argv[1], encoding="utf-8-sig")).get("remoteCamera") or {}
ok = camera.get("enabledAfter") is False
print(("PASS" if ok else "FAIL") + ": a client without permission gains nothing")
sys.exit(0 if ok else 1)
PY
fi
exit $verdict
