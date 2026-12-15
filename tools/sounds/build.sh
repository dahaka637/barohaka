#!/usr/bin/env bash
# Builds content/sounds/*.ogg from the synthesiser (needs python3 and ffmpeg with libvorbis).
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
out="$here/../../content/sounds"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
python3 "$here/nightvision.py" "$work"
for name in nightvision_on nightvision_off; do
  ffmpeg -loglevel error -y -i "$work/$name.wav" -c:a libvorbis -q:a 5 "$out/$name.ogg"
done
ls -l "$out"
