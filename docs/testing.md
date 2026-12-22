# Testing

How to run and add tests. Rules and fixture details live in the `tests` skill
(`.claude/skills/tests/SKILL.md`); this page is the map.

## Running

`tools/scripts/check.sh` is the one call: build, tests, sweeps and the Unity
compile, with summary lines only. Logs go to `out/check/`.

- `check.sh` (no args): scoped to the diff against `origin/main`. Source files
  map to test areas through `tools/scripts/test-impact.txt` and to sweep groups
  through `tools/scripts/sweep-impact.txt`; phases the diff cannot affect are skipped.
- `check.sh "<filter>"`: one test filter instead of the area selection.
- `--plan`: prints the phases, tiers run and skipped, then exits. Plan a past
  diff with `STABBY_PLAN_RANGE=<base>..<tip>` or `STABBY_PLAN_FILES="a b"`.
- `--full`: every phase, every test, `Category=Daily` included (daily.sh uses it).
- `--merge`: build and Unity always; all tests and sweeps only when the diff
  can change generation. Reads the world cache read-only. Goes ahead of
  waiting lane jobs and shares the machine when memory allows.
- `--no-unity` skips the Unity compile; `--probe` builds each kind and size
  alone to record clean memory peaks.

Tier T3 tests (`[Trait("Tier", "T3")]`, the heaviest tier) are skipped by a
scoped check unless the diff maps to generator code. `--plan` shows which ran.

Heavy jobs hold a slot: `check.sh` takes its own; run anything else heavy as
`bash tools/scripts/slot.sh dotnet test ...`. Never start `check.sh` inside a slot.
How many run at once follows free memory and cores, from the recorded peak, run
time and cores of the same command in `.git/stabby-checks.csv` (column 9 is
`kind:command detail`, 17 the mean cores). A command with no history is judged by
its kind. `python -I tools/scripts/slot-replay.py` replays recorded jobs through a rule.

## Time budgets

Every test has a budget of 10 s, or the ceiling in `tools/scripts/time-budget.txt`
(`budget.sh` reads it). A test or sweep group at 1.5x its budget prints a
`SLOW` line and is logged for a fix card; it never fails the check. Fix the
cause. Do not raise a budget to hide slowness; a new test must fit, or the
commit adds its line and says why.

The only time-based failure is the hang guard: a check with no test, sweep or
Unity log output for 15 minutes (`STABBY_HANG_SEC`) is stopped and fails as `hang`.

## World cache and builds

Tests read worlds through `TestWorlds` (`World`, `Get`, `Fresh`). Worlds are
built in stages and each stage is cached on disk by `WorldCache`
(`tools/Stabby.Cache`):

| Stage | Accessor | Holds |
|---|---|---|
| ground | `TestWorlds.World` | the generated world |
| rock | `TestWorlds.Rock` | ground plus the rock stage |
| natural | `TestWorlds.Natural` | rock plus natural features |
| placed | `TestWorlds.Place` (`Get` returns its parts) | man-made placement on top |

Ask for the earliest stage your assertion needs. `Fresh` builds uncached and is
only for a world you mutate. `STABBY_WORLD_CACHE=0` turns the cache off and
`=read` makes it read-only.

`bash tools/scripts/build-summary.sh out/check/builds.log` prints the stage lines
check.sh shows: hits/builds per stage, rebuilds, and needed-world evictions. `worlds.log` and `wait.log` in `out/check/` give
per-world build times and waits on the shared gate.

## Needs manifest

`tests/Stabby.World.Tests/needs.txt` lists the worlds each test reads
(`Class.Test stage:seed@size`). A full run writes it to `out/check/needs.txt`
(check.sh sets `STABBY_TEST_NEEDS`). The memory-bounded world LRU uses it so a
world that a test still needs is not evicted early.

- After a change to pins or to which worlds tests read, run `check.sh "" --full`
  and copy the file when it prints `needs: manifest stale, N tests differ`.
- `STABBY_TEST_PREFETCH=1` builds the listed cold worlds up front. Off by default.

## World guard

`WorldGuard` hashes every shared world when a test first gets it and again at
release and at process exit. A test that mutated a shared world fails the run
with `WorldGuard: <name>`. Use `TestWorlds.Fresh` when you need to change a
world. `STABBY_WORLD_GUARD=0` disables the check; use it only to bisect, never
to commit around a violation.

## Seed pins

A test that needs a feature only the pipeline makes declares a `Want` in
`TestSeeds` and reads it with `TestSeeds.Pin`; it never hard-codes a seed.
`tests/Stabby.World.Tests/seed-pins.txt` holds the pinned seeds for the current
`GeneratorVersion`. check.sh runs `pins.sh --if-stale` before the tests; run
`bash tools/scripts/pins.sh` yourself after a generator change, `pins.sh <Want>`
to recheck one pin, `pins.sh --all` to rescan from seed 1. Commit the new file.

## Adding a test

1. Put it in a class with `[Trait("Area", "<Area>")]`. `TestImpactTests` fails
   if a test class has none; valid areas are listed there and in `test-impact.txt`.
2. Mark the heaviest tests `[Trait("Tier", "T3")]` so scoped checks can skip them.
3. Read worlds from `TestWorlds`, never mutate them, never pin a fingerprint.
4. Put invariants in `WorldChecks` so the CLI sweep checks them too.
5. Stay inside the budget; add a `time-budget.txt` line only with a reason.
6. Run `check.sh --plan` to confirm your test is selected, then `check.sh`.
