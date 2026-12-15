# Changelog

Format: [Keep a Changelog](https://keepachangelog.com/). Versions: [SemVer](https://semver.org/).

## [1.1.0] — 2026-12-15

### Added
- Barohaka as a mod in the game's mod list, for Windows and Linux: subscribe on the Workshop, or extract the release
  zip into `LocalMods`, and enable it. Nothing in the game's files changes; disabling it in the mod list takes it all
  down. The Linux install into the game itself stays as the other way; with both present, that copy runs.

### Changed
- The start-up check also covers the graphics library the game ships per platform, so a mismatch turns Barohaka off
  with its name instead of failing during a round.

## [1.0.0] — 2026-12-15

First public release, for Barotrauma 1.15.38.1 on Linux. Earlier versions were private test builds.

Included: aim prediction and aimlock for turrets and handheld firearms, the smart vision visor (outlines, hazards,
intel, infrared laser, tracers, grenade warnings and throw prediction), ally hostility tracking, the tactical map, the
enhanced sonar, threat arrows, the free camera, the F3 training menu with loadouts (off by default), the server side
for traitor intel and the free camera's streaming, the installer and translations into twelve languages. See the
[README](README.md) for what each one does.
