# Test failure diagnostics (2026-12-19)

Follows `test-coupling.md`. Goal: better evidence, not fewer red tests. Nothing here weakens an assertion, changes a Want, a pin, coverage or the generator.

## Changes

Commit 5a374259 on `b/test-diag`.

- `tests/Stabby.World.Tests/TestSeeds.cs`: `PreconditionUnmet : XunitException`, message prefixed `PRECONDITION UNMET:`. Thrown by the four existing precondition paths (stale pin and lost feature in `SeedOf`, pinned seed lost its feature and rescan found none in `Pin`). Still a failure. The scanner adds one `MOVE` line to `pins.log` per moved or new pin, and a count of rechecked pins that held.
- `tools/scripts/fail-classes.sh` (new): classifies each failed test or check from `out/check`. Tests come from `out/check/tests.trx` (exception type, message, failing frame); sweeps from their violation lines; other steps from the step name and exit state. Prints `failures: N (...)` and one line per failure. `--csv` gives the short form.
- `tools/scripts/check.sh`: the tests step writes `out/check/tests.trx`. A FAILED run prints the classification under the result, and csv column 11 now holds `class=count;...` instead of the old single word. The old `fail_class` in `slot-lock.sh` is still used by `slot.sh` and is unchanged.
- `tools/scripts/pins.sh`: the summary counts `MOVE` lines and says they are evidence to review, not an acceptance.
- `.claude/skills/tests/SKILL.md`: describes MOVE lines, PreconditionUnmet and the classes.

## Classes and how they are decided

| class | decided from |
|---|---|
| fixture | exception type `PreconditionUnmet` in the TRX; `pins: no seed 1-` in pins.log for a failed pins step |
| invariant | sweep violation lines (`seed N size M:` under a `seeds at` summary with N violations); a test whose failing frame is an `Assert.Empty/Null` over `WorldChecks.*`, directly or through a variable it filled in the 3 lines before |
| behaviour | an `Xunit.Sdk` assertion failure (no type prefix) that is not an invariant |
| infra | killed/hang/lock steps; build file locks or paging (MSB3027/3021); test host aborted or crashed; exception types for OOM, IO, access, timeout and cancellation; a sweep that died with one of those types before its summary |
| unclassified | any other exception type (e.g. `InvalidOperationException` from `.First()`), WorldGuard, a failed step with no failed test and no known cause |

Build, lint, eol, unity and probe failures are listed as "other failed steps", not counted as test classes. The full TRX and step logs stay in `out/check`; the classifier only adds lines.

## Examples

Fixture (real, seed-pins header set to an old generator in a scratch run, then restored):

```
failures: 1 (1 fixture)
  fixture TownWorksTests.DryFarmTownsGetAWindmillAndAdobeTownsAGin: Stabby.World.Tests.PreconditionUnmet : PRECONDITION UNMET: pin Windmill (a windmill at 256) is stale for generator 438; run tools/scripts/pins.sh ...
```

Other classes (synthetic TRX and sweep log built from past real messages, run through the same script):

```
failures: 7 (1 behaviour, 4 invariant, 1 infra, 1 unclassified)
  invariant sweep256: seed 13 size 256: overhang at 1,2 leaves
  invariant CaveTests.HallsBuildAtFullSize: Assert.Empty() Failure: Collection was not empty Collection: ["cave stream in labyrinth"]
  invariant WorldFileTests.BakedWorldLoadsBackStable: Assert.Empty() Failure: overhang
  behaviour TownWorksTests.X: Assert.True() Failure
  infra A.Oom: System.OutOfMemoryException : Exception of type
  unclassified A.Ioe: System.InvalidOperationException : Sequence contains no elements
```

csv column 11 for that run: `behaviour=1;invariant=4;infra=1;unclassified=1`.

Pin moves in `pins.log` look like this (format of the new line, filled in with the 12-19 ShrineAndMarket move, which was logged before MOVE lines existed):

```
MOVE pin ShrineAndMarket (a town shrine and a town market) at 256: 25 -> 26, generator 439: Want or its inputs changed (old seed fails Has under the same generator)
```

Reasons: `new Want`, `size changed from X`, `generator change (old seed fails Has, another seed has it)`, `feature lost (old seed fails Has, no seed in range has it)`, `feature lost under the same generator (...)`, `Want or its inputs changed (...)`. FRAGILE lines are unchanged.

## Current breakdown

`check.sh` with no arguments on 5a374259: **ok**, 443 s after a 202 s wait for the slot lock. 631 tests, 629 passed, 2 skipped (scan tests); sweeps 256 and 512 had 0 violations; unity 0 errors; eol ok. 0 failures in every class. The run kept its usual SLOW and WARN lines (for example sweep 256 checks 196 s against an 85 s budget, town edit-checks-per-point 325.5 against 14.07 at 512). These are older timing issues, not failures.

## Baseline since 12-10

Sources: `.git/stabby-checks.csv` (read only), surviving `out/check` logs in the main repo and worktrees, commit messages.

- The csv has 4229 rows since 12-10, 1195 of them failed: 982 adhoc, 164 scoped, 24 alone, 16 merge, 9 full. Adhoc rows record no step. Of the 213 failed check.sh rows, the most common step sets are `tests` (39), `tests runaway-cleared` (21), `tests rerun-tests runaway-cleared` (15), `lint tests` (15), `runaway` (11), `tests sweep256` (10).
- The old class column can't be trusted. It is blank on 715 failed rows, `world-check` on 430 and `infra` on 50. At least three `infra` rows (rock-tone 13:23 and 13:38, coast-cliffs 14:29) have logs that show invariant failures.
- **Most runs can't be classified.** Each tree's `out/check` is overwritten by its next run, so about 4 failed rows still match a log. Logs that survive in each tree add a few more failures, but fewer than 1% of failed rows have usable evidence.

From the surviving logs, one count per independent failure:

| class | count | evidence |
|---|---|---|
| fixture | 1 (+1 suspected) | rock-roughness 12-17: the Samples/CaveTests constructor's "pinned seed 1 at 512 no longer has a crystal cell" failed 37 tests, counted once. Suspected: `DiscoveryTests.FumaroleFieldsSitOnHotspotGround` `Assert.NotEmpty` on fixed seed 46 (undeclared precondition, so it would now show as behaviour) |
| invariant | 8 | carved-face folds (rock-roughness); cave stream on the floor, overhang leaves ground unchanged (coast-cliffs: one defect in a test and in sweep 256, counted once); unreached trail, 49% low beach, overhang (rock-tone) |
| behaviour | 1 | `DungeonLinkTests` `Assert.DoesNotContain` |
| infra | 0 in logs | about 70 csv rows marked runaway, runaway-cleared or rerun-tests give no cause |
| mixed runs | 1 | rock-roughness (fixture + invariant) |

Commit messages, counted separately because a commit is not a failed run: 6 that name a lost feature (59f1f88f, a5ce3a7f, 8440fdf0, 3b21e3d5, 280bd24d, 58f6387e), about 12 invariant fixes (e.g. d1da4051, 69f1e822, edb3676e, 2a504602), 1-3 loosely infra (1370182f, f121f9fc, 607a0da5). About 60 plain repin commits are not counted as fixture failures, because a repin next to a failure doesn't show that the failure came from the fixture.

Reading: in the small sample, invariant failures are the most common, and fixture failures are rare but take down many tests at once. The sample is too small to rank causes with confidence.

## Fixture discovery cost

Measured from `pins.log` files of the generator 439 lanes. No pins.sh dry-run mode exists and none was added; I did not run pins.sh.

- **First resolution vs stale pin.** A new Want at a size scans until its seeds cover it. For example, SteppedTown at 48 needed 5 worlds in 9 s. A stale pin rescans from the kept seeds (ShrineAndMarket: 8 worlds in 5 s from cache, moved 25 -> 26). Small sizes are cheap either way.
- **Generator bump.** Every size rechecks every kept seed, even if no pin moves. cave-bank's full recheck: 256: 9 worlds 109 s (peak 2.5 GB); 512: 9 worlds 185 s (9.5 GB); 1024: 1 world 59 s (7.3 GB); 2048: 2 worlds 100 s (8.9 GB). That is **21 worlds, about 450 s** per bump, and no world was needed beyond the shared kept seeds. slab-trail's 256 recheck took 100 s; coast-cliffs needed 3 worlds at 1024 (1 new seed) and 4 at 2048, 271 s together.
- **Overlap.** `seed-pins.txt` has 55 Wants on 21 seeds: 35 on 9 seeds at 256 (seeds 13 and 26 serve 10 each), 15 on 9 at 512, 3 on 1 at 1024, 2 on 2 at 2048. The per-size shared scan already uses this overlap, so a bump costs worlds per seed, not per Want.
- **Cache reuse.** The scanner places worlds through `TestWorlds.Place`, so it uses WorldBudget reservations and the staged disk `WorldCache`. The disk cache is keyed by content and code hash, so after a generator or code change it starts cold, which is exactly when pins.sh runs. Its in-process LRU is not shared with the test process, because pins.sh and the tests are separate `dotnet test` runs.
- **Competition.** In check.sh the pins step runs before tests in the same slot, alongside the sweeps and Unity. Scan batches are 8/4/2 worlds by size, and heap peaks up to 9.5 GB under the 24 GB cap, so a bump-time recheck competes with the sweeps for CPU and memory. Sizes are scanned one after another.
- **Cascade.** One generator bump makes every size recheck, about 21 worlds and 7.5 min, even when every pin holds (cave-bank: all held). The cost tracks kept seeds, not Wants.

## Ambiguous cases

- Presence checks on fixed or Default seeds that are not declared Wants show as behaviour, not fixture (Fumarole on seed 46 is the known case).
- Fixture or constructor failures in a shared class (the Samples ctor) fail every test in the class with the ctor's exception type. They are counted per test, unless the ctor uses `Pin`/`SeedOf`.
- Typed exceptions that are not assertions (`InvalidOperationException` from `.First()` on an empty query) are unclassified, though they usually mean a missing feature.
- Invariant detection depends on the failing line's shape. A WorldChecks result that is passed through a helper before the assert shows as behaviour.
- Under the same generator, a pin move can't tell an edited Want from changed content or helper code. The MOVE reason names both.
- Runaway and runaway-cleared rows carry no cause. WorldGuard trips are unclassified.

## Proposed next phase

1. **Keep evidence per run.** Copy `tests.trx` and the classifier lines into a per-run archive, such as `.git/stabby-check-runs/<time>-<branch>/`, with a size cap, so later audits aren't limited to the 1% of runs whose logs survive. Record a cause for runaway kills (which test, heap, RSS).
2. **Declare hidden preconditions.** Turn presence asserts on fixed seeds (start with Fumarole on 46) into Wants, so a lost feature shows as fixture and not behaviour.
3. **Cheaper generator-bump recheck.** Recheck the kept seeds of all sizes in one budgeted batch rather than size after size. Skip the recheck when the stages a Want reads have the same cache key as before. Both reuse WorldBudget and WorldCache; neither needs a new subsystem.
4. **Run pins outside the sweeps' memory window.** Order or gate the pins step so a bump-time recheck doesn't overlap the 512 sweep.
5. Revisit the class counts after about two weeks of archived runs, before changing any test.
