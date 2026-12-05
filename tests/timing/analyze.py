"""Validate actual-DLL timing trials. Python standard library only."""
import argparse
import collections
import json
import statistics
from pathlib import Path


def stats(values):
    return dict(n=len(values), mean=statistics.mean(values),
                sd=statistics.stdev(values) if len(values) > 1 else 0,
                min=min(values), max=max(values))


def audit_production_matrix(rows, smoke=False):
    expected = {(speed, scenario, repeat, cap, mode)
                for speed in ["Fast", "Normal", "Instant"]
                for scenario in ["expanded", "axebots"]
                for repeat in (range(1, 4) if speed == "Fast" and not smoke else [1])
                for cap in ([60, 144, 500] if speed == "Fast" and not smoke else [60])
                for mode in ["off", "on"]}
    keys = [(r["fastMode"], r["scenario"], r["repeat"], r["cap"], r["mode"]) for r in rows]
    assert len(keys) == len(set(keys)), "Duplicate production trial"
    assert set(keys) == expected, "Incomplete production matrix"
    states = {}
    for row in rows:
        assert row["physicsModeCalls"] == 0 and row["selectedRemaining"] == 0, "Production lifecycle/native-mode failure"
        result = row["result"]
        key = row["fastMode"], row["scenario"]
        state = result["initial"], result["final"]
        assert states.setdefault(key, state) == state, "Production state drift"
        assert result["elapsedMs"] > 0 and result["achievedFps"] > 0 and result["maxFrameMs"] > 0, "Missing production timing"


def summarize_production(root, smoke=False):
    rows = json.loads((root / "results.json").read_text())
    audit_production_matrix(rows, smoke)
    load = json.loads((root / "production-load.json").read_text())
    assert load["failedPatches"] == 0
    expected_owners = {"CFCRacingMod.Timing." + name for name in ["PhysicsWaitPatch", "ScopedCardDrawTweenPatch", "ActionExecutorWaitPatch", "ZeroCallbackTweenPatch", "ShuffleCadencePatch"]}
    assert {o for o in load["owners"] if o.startswith("CFCRacingMod.Timing.")} == expected_owners
    assert not set(load["owners"]) & {"CFCRacing.PhysicsWaitStage1", "CFCRacing.ScopedCardPileStage2", "CFCRacing.Stage3Hygiene"}
    checks = json.loads((root / "production-checks.json").read_text())
    expected_checks = {("transaction_rollback", None, None)}
    for enabled in [False, True]:
        expected_checks |= {(kind, enabled, None) for kind in ["executor_completed", "executor_pending", "executor_cancel", "executor_fault", "zero_callback", "zero_cancel", "zero_owner_exit", "zero_subtween"]}
        expected_checks |= {("timer_guard", enabled, hz) for hz in [60, 120]}
    expected_checks |= {("scoped_" + kind, None, None) for kind in ["unawaited", "toggle_off", "owner_reentry", "cancel", "scale_change", "normal", "instant"]}
    keys = [(c["kind"], c["detail"].get("enabled"), c["detail"].get("hz")) for c in checks]
    assert len(keys) == len(set(keys)) and set(keys) == expected_checks, "Incomplete production boundaries"
    assert all(c["pass"] is True for c in checks), "Production boundary failure"
    assert all(c["detail"]["elapsedMs"] >= 50 for c in checks if c["kind"] == "timer_guard"), "Timer guard did not wait"
    traces, groups = {}, collections.defaultdict(list)
    for row in rows:
        assert row["seedline"] == load["seedline"]
        trace = json.loads((root / row["sample"] / "rng-trace.json").read_text())
        assert trace, "Empty production RNG trace"
        assert not load["seedline"] or any(e["scope"].startswith("[") for e in trace), "Missing Seedline address samples"
        key = row["fastMode"], row["scenario"]
        assert traces.setdefault(key, trace) == trace, "Production RNG trace drift"
        groups[*key, row["mode"], row["cap"]].append(row["result"])
    summary = []
    for (speed, scenario, mode, cap), results in sorted(groups.items()):
        summary.append(dict(fastMode=speed, scenario=scenario, mode=mode, cap=cap,
                            elapsedMs=stats([r["elapsedMs"] for r in results]),
                            achievedFps=stats([r["achievedFps"] for r in results]),
                            maxFrameMs=max(r["maxFrameMs"] for r in results)))
    return dict(combatTrials=len(rows), boundaryChecks=len(checks), seedline=load["seedline"], groups=summary)


def production_markdown(s):
    lines = ["# Built-mod timing validation", "",
             f'{s["combatTrials"]} combat trials and {s["boundaryChecks"]} boundary checks passed. Seedline loaded = {s["seedline"]}.', "",
             "Initial/final states and nonempty RNG traces match within each speed/scenario. All trials drained the selected registry and recorded zero observed physics-mode calls.", "",
             "| Speed | Scenario | Toggle | Cap | Time ms (mean ± SD) | Achieved FPS | Max frame ms | Trials |",
             "| --- | --- | --- | ---: | ---: | ---: | ---: | ---: |"]
    for g in s["groups"]:
        lines.append(f'| {g["fastMode"]} | {g["scenario"]} | {g["mode"]} | {g["cap"]} | {g["elapsedMs"]["mean"]:.2f} ± {g["elapsedMs"]["sd"]:.2f} | {g["achievedFps"]["mean"]:.1f} | {g["maxFrameMs"]:.2f} | {g["elapsedMs"]["n"]} |')
    return "\n".join(lines) + "\n"


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("root", type=Path)
    parser.add_argument("--smoke", action="store_true")
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    summary = summarize_production(args.root, args.smoke)
    report = production_markdown(summary)
    if args.output:
        args.output.mkdir(parents=True, exist_ok=True)
        (args.output / "summary.json").write_text(json.dumps(summary, indent=2) + "\n")
        (args.output / "measurements.md").write_text(report, encoding="utf-8")
    print(report)
