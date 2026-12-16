#!/usr/bin/env bash
# Starts the installed game headless (dedicated server) or the client, waits for Barohaka's start-up lines, stops it and
# prints them. The game's configuration files are backed up first and restored on exit.
# Usage: tools/smoke.sh server|client [seconds]
set -euo pipefail
side="${1:-server}"
limit="${2:-120}"
root="$(cd "$(dirname "$0")/.." && pwd)"
game="$(cd "$root/../.." && pwd)"
work="$root/build/smoke-$side"
log="$work/output.log"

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
cp -p "$game/config_player.xml" "$work/config_player.xml.bak"
cp -p "$game/serversettings.xml" "$work/serversettings.xml.bak"
pid=""
restore() {
  if [[ -n "$pid" ]]; then kill "$pid" 2>/dev/null || true; wait "$pid" 2>/dev/null || true; fi
  cp -p "$work/config_player.xml.bak" "$game/config_player.xml"
  cp -p "$work/serversettings.xml.bak" "$game/serversettings.xml"
}
trap restore EXIT

cd "$game"
if [[ "$side" == server ]]; then
  pw="$(od -An -N8 -tx1 /dev/urandom | tr -d ' \n')"
  ./DedicatedServer -public false -upnp false -name BarohakaSmoke -password "$pw" -port 27125 -queryport 27126 </dev/null >"$log" 2>&1 &
  ready='\[Barohaka\] \[server\] ready|did not start|stays off'
else
  ./Barotrauma -skipintro </dev/null >"$log" 2>&1 &
  ready='\[Barohaka\] \[client\] ready|did not start|stays off'
fi
pid=$!
timeout "$limit" bash -c "tail -n +1 -F '$log' 2>/dev/null | grep -m1 -E '$ready'" >/dev/null || echo "timeout: no Barohaka start-up line within ${limit}s"
grep -E '\[Barohaka\]' "$log" || echo "no Barohaka lines in the output"
