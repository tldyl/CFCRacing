# Combat timing validation

The production setting `normalizeFpsTiming` defaults on (`统一战斗时序` in general settings). It enables physics waits with a 1 µs epsilon, explicitly scoped draw-tween carry, non-polling action completion, immediate callback-only tweens and normalized shuffle cadence. Features install transactionally under independent Harmony owners. Disabling the setting restores native behavior for new operations while in-flight cleanup finishes. `TimerPatch.cs` and RNG/Seedline implementations are unchanged.

## Run

Requires Windows, PowerShell 7, .NET 9, STS2 and RitsuLib installed through Steam. Pass `-GameDir` if the default location differs. Seedline is optional and required only for `-WithSeedline`.

```powershell
# Rendered, actual-DLL tests in a copied host with an isolated profile.
./tests/timing/run.ps1 -Smoke
./tests/timing/run.ps1 -Smoke -WithSeedline
# Full matrix: three Fast trials at caps 60/144/500, plus Normal/Instant checks.
./tests/timing/run.ps1
python tests/timing/analyze.py <run-directory> --smoke --output <report-directory>
# Omit --smoke when analyzing the full 44-trial matrix.
python -m unittest discover -s tests/timing -p test_analyze.py
```

Outputs default to Git-ignored `.godot/timing-tests`. The launcher builds with `DeployToGame=false` and does not write into the installed game's mods or profile. The generated test resource pack uses repository assets. No standalone timing implementation or CLR task hook is installed by this harness.

Each launch checks all five production Harmony owners and zero failed patches, then runs 28 actual-DLL boundary cases. These cover rollback after an observed partial install, action completion/cancellation/fault logging, callback entry rejection and subtween exclusion, 60/120 Hz timer selection, unawaited-entry eviction, toggle-off cleanup, owner reentry, cancellation, time-scale changes and Normal/Instant behavior. The two deterministic workloads cover enemy turns and queued plays → shuffle → draw → exhaust. Trials compare initial/final states and nonempty RNG traces, require selected entries to drain, and log achieved FPS and maximum frame time. Seedline trials also require address samples. Four analyzer unit tests exercise valid/incomplete/duplicate matrices, state/native-mode/registry failures, missing boundaries and empty/divergent RNG traces.

## Results

The investigation branch `codex/timing-checkpoint` at `3f24225` preserves the full history. Its validated production sources are unchanged in this focused PR. The original STS2 0.114.0 / RitsuLib 0.6.16 rendered validation passed **44 matrix trials, 12 Seedline smoke trials and 28 boundary cases per setup**, with `FailedPatches=0` and identical initial/final states and RNG traces within each speed/scenario. The 44-trial matrix contains 40 retained measurements plus four freshly collected Instant trials after narrowing an exhaust observation counter to exclude ambient VFX. It is not 44 fresh reruns.

Fast-mode times below are mean ± sample SD in milliseconds, three trials per cell. No outliers were excluded.

| Scenario | Toggle | Cap 60 | Cap 144 | Cap 500 | 60–500 gap |
| --- | --- | ---: | ---: | ---: | ---: |
| AxebotsNormal | Off | 2719.92 ± 17.30 | 2568.23 ± 3.50 | 2523.91 ± 9.38 | 196.01 |
| AxebotsNormal | On | 2496.61 ± 9.53 | 2495.70 ± 6.17 | 2489.07 ± 8.34 | 7.54 |
| Expanded | Off | 3420.19 ± 41.71 | 3217.91 ± 43.96 | 3165.79 ± 9.57 | 254.40 |
| Expanded | On | 3289.90 ± 4.82 | 3246.82 ± 11.56 | 3264.91 ± 9.26 | 24.99 |

Normalization is not uniformly faster. Expanded combat at cap 500 takes 99.12 ms longer than native timing while substantially reducing the cross-cap gap. At that cap, achieved FPS averaged 296/315 for Axebots and 177/174 for expanded combat (off/on). Expanded combat did not sustain cap 144 either. The maximum Fast-mode frame was 49.34 ms. These workloads do not establish a universal timing bound or race-wide fairness.

Normal and Instant each passed both workloads with the toggle off/on at cap 60. Instant bypasses all five interventions and is a correctness smoke check, not a performance comparison. Seedline 0.1.6 passed the same 12 single-cap checks and 28 boundaries; its multi-cap performance matrix was not rerun. Fast Seedline times were 2726.19 → 2485.76 ms for Axebots and 3426.46 → 3304.89 ms for expanded combat.

The original evidence remains locally under `.godot/timing-investigation` in runs `run-8a4df31b-3479-4c19-8d27-d1bde96691a1` (matrix, retaining 40 rows from `run-0fb550a1-b7a5-4284-bebf-84e9a999b394`) and `run-d44abb54-570e-4ae7-9f4a-51485e5ce05b` (Seedline). Their production DLL SHA-256 is `9A207EDBBB8DC2A81582573265BDE224B4DF4F583012FCBDD9D6BC6FC2715FEA`. Raw traces and obsolete prototypes are deliberately not part of this PR.

The focused harness was freshly revalidated with **12 smoke trials and 28 boundary checks per setup (24 trials total)**, with and without Seedline, plus all four retained analyzer tests. These cap-60 runs are `run-eaf142da-d43d-4841-99ad-e5b7255d0e74` and `run-4ff738ff-b47b-4f25-ae5f-8ef409a1139d` under the same local evidence directory. The rebuilt production DLL is `2052C392516B02AD9BF886BE5722F94E1AC1572E03FC680C55BB5500610EB698`; its timing IL matches the original validated DLL exactly. The historical full matrix also passes the focused analyzer. This extraction does not claim a fresh multi-cap performance run.

The production rebuild has **0 errors and 109 pre-existing warnings**, with no new timing-file warnings. A compiled timing-IL audit found no `Tween.SetProcessMode` calls. Late observers recorded zero physics-mode calls but are not an exhaustive audit of previously inlined native call sites. Logs retain intentional fault-test errors, known asset-loader `Invalid Task ID` messages, generated-pack UID fallback warnings and shutdown resource messages. One RitsuLib save-write failure during run setup restored its backup; the same error also appears in the original matrix. This suite does not establish persistence correctness. No new timing runtime exception was observed. Timer phase tests validate physics/idle selection, not an exact epsilon measurement. No synthetic wait/tween boundary workaround is included.
