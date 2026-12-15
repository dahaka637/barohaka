"""Turns a scenario report into a pass/fail verdict (docs/06 §3). Usage: check_report.py sp|mp-client|mp-server report.json
Exits non-zero, listing every violated expectation. Limits are the documented budgets and accuracy bounds."""
import json
import sys

MEAN_BUDGET_MS = 0.15          # NFR-01: per module, mean per tick
HARPOON_MAX_ERROR_M = 0.25     # flight model against a real railgun harpoon over 2 s (measured 0.016 m; 2.9 m without the rope)
MIN_HITS_WITHOUT_KILL = 3
MIN_TRACKING_SAMPLES = 300      # sampled every frame (~190/s here): about 1.5 s of steady tracking
TRACKING_MEDIAN_RAD = 0.02     # steady tracking, singleplayer (measured 0.003-0.008)
TRACKING_MEDIAN_RAD_MP = 0.04  # over a connection, with arc-limit crossings in the encounter


def main(kind: str, path: str) -> int:
    try:
        report = json.load(open(path, encoding="utf-8-sig"))
    except (OSError, ValueError) as error:
        print(f"FAIL: no readable report at {path}: {error}")
        return 1
    problems = []
    if report.get("failure"):
        problems.append(f"scenario failure: {str(report['failure'])[:300]}")
    if kind in ("sp", "mp-client"):
        for name, module in report.get("modules", {}).items():
            if module.get("lastFailure"):
                problems.append(f"module {name} failed: {module['lastFailure']}")
            if module.get("disabledReason"):
                problems.append(f"module {name} disabled: {module['disabledReason']}")
            if module.get("enabled") and module.get("meanMs", 0) > MEAN_BUDGET_MS:
                problems.append(f"module {name} mean {module['meanMs']:.3f} ms over the {MEAN_BUDGET_MS} ms budget")
        tracking = report.get("tracking")
        limit = TRACKING_MEDIAN_RAD if kind == "sp" else TRACKING_MEDIAN_RAD_MP
        if not isinstance(tracking, dict):
            problems.append("no tracking measurement")
        elif tracking["samples"] < MIN_TRACKING_SAMPLES:
            problems.append(f"only {tracking['samples']} steady tracking samples (need {MIN_TRACKING_SAMPLES})")
        elif tracking["medianRad"] > limit:
            problems.append(f"tracking median {tracking['medianRad']:.4f} rad over {limit}")
        weak = report.get("weakPoint") or {}
        if not weak.get("limb") or not (weak.get("expected") or 0) > 0:
            problems.append(f"no weak-point evaluation for the locked creature ({weak!r})")
        fire = report.get("fire") or {}
        # A kill, or for a weak, scattering gun (the chaingun's 9.5 degree spread) at least three confirmed hits: either
        # proves the lead end to end without making the verdict a test of the weapon's damage.
        if not fire.get("targetKilled") and (fire.get("hits") or 0) < MIN_HITS_WITHOUT_KILL:
            problems.append(f"the locked target was neither killed nor hit {MIN_HITS_WITHOUT_KILL} times ({fire.get('hits')} hits)")
        elif not fire.get("hitSeen"):
            problems.append("the locked target was killed but the HUD saw no hit")
    if kind == "sp":
        expected = {
            ("settingsTab", "present"): True,
            ("camera", "active"): True,
            ("camera", "losRestored"): True,
            ("camera", "cameraReturned"): True,
            ("catalog", "bandagesAdded"): 1,
        }
        for (section, key), value in expected.items():
            if (report.get(section) or {}).get(key) != value:
                problems.append(f"{section}.{key} is {(report.get(section) or {}).get(key)!r}, expected {value!r}")
        if report.get("minZoomAwayFromTurret") is not None and report.get("minZoomAtTurret") == report.get("minZoomAwayFromTurret"):
            problems.append("the turret zoom was not restored after leaving the turret")
        templates = report.get("roundTemplates") or {}
        # The pulse laser bolt is a hitscan round that can be gone before the comparison; every other one must be there.
        missing = [m for m in (templates.get("missing") or []) if m != "pulselaserbolt"] if isinstance(templates, dict) else None
        if not isinstance(templates, dict) or missing:
            problems.append(f"round definitions were not all compared (missing {missing!r})")
        elif templates.get("mismatches"):
            problems.append(f"round definitions disagree with the game: {templates['mismatches'][:4]}")
        armor = report.get("armor") or {}
        if not armor.get("compared"):
            problems.append(f"the armor check did not run ({armor!r})")
        elif armor.get("mismatches"):
            problems.append(f"weak-point probe disagrees with the game: {armor['mismatches'][:3]}")
        elif not armor.get("directionalLimbs"):
            problems.append("no direction-dependent armor was exercised")
        harpoon = report.get("harpoon") or {}
        if harpoon.get("skipped") and report.get("turret") not in ("railgun", "coilgun"):
            pass  # a turret profile without harpoons (pulse laser)
        elif (harpoon.get("ticks") or 0) < 60:
            problems.append(f"harpoon flight too short to judge: {harpoon.get('ticks')} ticks ({harpoon.get('loaded')})")
        elif harpoon["maxErrorM"] > HARPOON_MAX_ERROR_M:
            problems.append(f"harpoon flight model off by {harpoon['maxErrorM']:.3f} m (limit {HARPOON_MAX_ERROR_M})")
        elif harpoon["maxErrorWithoutRopeM"] < max(0.5, 10 * harpoon["maxErrorM"]):
            problems.append("the rope's pull did not show in the harpoon's flight")
        targets = (report.get("handheld") or {}).get("targets") or []
        if not any(" Hit " in t for t in targets):
            problems.append("no handheld solution")
        handheld_weak = (report.get("handheld") or {}).get("weakPoint") or []
        if not any(isinstance(w, dict) and (w.get("expected") or 0) > 0 for w in handheld_weak):
            problems.append(f"no weak-point evaluation for the handheld focus ({handheld_weak!r})")
        flooded = (report.get("handheld") or {}).get("flooded") or {}
        if flooded.get("submerged") != 1:
            problems.append(f"the flooded room did not put the weapon underwater ({flooded.get('submerged')!r})")
        elif not any(" Hit " in t for t in flooded.get("targets") or []):
            problems.append("no handheld solution in the flooded room")
        hitscan = (report.get("handheld") or {}).get("hitscan") or {}
        if not hitscan.get("hitscan"):
            problems.append(f"the hitscan weapon was not modelled as hitscan ({hitscan.get('shot')!r})")
        elif not any(" Hit " in t for t in hitscan.get("targets") or []):
            problems.append("no hitscan solution")
    if kind == "mp-client":
        camera = report.get("remoteCamera") or {}
        if camera.get("enabledBefore") is not False:
            problems.append("the far creature was not frozen before the free camera")
    if kind == "mp-server" and not report.get("killed"):
        problems.append("the server saw no kill")
    for problem in problems:
        print(f"FAIL: {problem}")
    if not problems:
        print(f"PASS: {kind} {path}")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1], sys.argv[2]))
