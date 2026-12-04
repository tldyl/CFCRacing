import json
import tempfile
import unittest
from pathlib import Path


class ProductionAuditTests(unittest.TestCase):
    def rows(self, smoke=False):
        return [dict(fastMode=speed, scenario=scenario, repeat=repeat, cap=cap, mode=mode,
                     physicsModeCalls=0, selectedRemaining=0,
                     result=dict(initial={"hp": 80}, final={"hp": 70}, elapsedMs=100, achievedFps=60, maxFrameMs=17))
                for speed in ["Fast", "Normal", "Instant"] for scenario in ["expanded", "axebots"]
                for repeat in (range(1, 4) if speed == "Fast" and not smoke else [1])
                for cap in ([60, 144, 500] if speed == "Fast" and not smoke else [60])
                for mode in ["off", "on"]]

    def test_complete_and_smoke(self):
        from analyze import audit_production_matrix
        for smoke, count in [(False, 44), (True, 12)]:
            rows = self.rows(smoke)
            self.assertEqual(len(rows), count)
            audit_production_matrix(rows, smoke)

    def test_missing_duplicate_wrong_toggle(self):
        from analyze import audit_production_matrix
        for mutation in [lambda r: r.pop(), lambda r: r.append(r[0]), lambda r: r[0].update(mode="combined")]:
            rows = self.rows()
            mutation(rows)
            with self.assertRaises(AssertionError):
                audit_production_matrix(rows)

    def test_state_native_mode_and_registry(self):
        from analyze import audit_production_matrix
        for mutation in [lambda r: r.update(physicsModeCalls=1), lambda r: r.update(selectedRemaining=1),
                         lambda r: r["result"].update(final={"hp": 69}), lambda r: r["result"].update(achievedFps=0)]:
            rows = self.rows()
            mutation(rows[0])
            with self.assertRaises(AssertionError):
                audit_production_matrix(rows)

    def test_report_and_rejected_evidence(self):
        from analyze import summarize_production
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            rows = self.rows(True)
            for i, row in enumerate(rows):
                row.update(sample=str(i), seedline=False)
                (root / str(i)).mkdir()
                (root / str(i) / "rng-trace.json").write_text('[{"scope":"combat","seed":"123"}]')
            (root / "results.json").write_text(json.dumps(rows))
            load = dict(failedPatches=0, seedline=False, owners=["CFCRacingMod.Timing." + name for name in
                        ["PhysicsWaitPatch", "ScopedCardDrawTweenPatch", "ActionExecutorWaitPatch", "ZeroCallbackTweenPatch", "ShuffleCadencePatch"]])
            (root / "production-load.json").write_text(json.dumps(load))
            checks = [dict(kind="transaction_rollback", pass_=True, detail={})]
            for enabled in [False, True]:
                checks += [dict(kind=kind, pass_=True, detail=dict(enabled=enabled)) for kind in
                           ["executor_completed", "executor_pending", "executor_cancel", "executor_fault", "zero_callback", "zero_cancel", "zero_owner_exit", "zero_subtween"]]
                checks += [dict(kind="timer_guard", pass_=True, detail=dict(enabled=enabled, hz=hz, elapsedMs=100)) for hz in [60, 120]]
            checks += [dict(kind="scoped_" + kind, pass_=True, detail={}) for kind in
                       ["unawaited", "toggle_off", "owner_reentry", "cancel", "scale_change", "normal", "instant"]]
            for check in checks:
                check["pass"] = check.pop("pass_")
            (root / "production-checks.json").write_text(json.dumps(checks))
            summary = summarize_production(root, True)
            self.assertEqual(summary["boundaryChecks"], 28)
            self.assertEqual(len(summary["groups"]), 12)
            for bad_trace in [[], [{"scope": "combat", "seed": "456"}]]:
                (root / "0" / "rng-trace.json").write_text(json.dumps(bad_trace))
                with self.assertRaises(AssertionError):
                    summarize_production(root, True)
            (root / "0" / "rng-trace.json").write_text('[{"scope":"combat","seed":"123"}]')
            checks.pop()
            (root / "production-checks.json").write_text(json.dumps(checks))
            with self.assertRaisesRegex(AssertionError, "Incomplete production boundaries"):
                summarize_production(root, True)


if __name__ == "__main__":
    unittest.main()
