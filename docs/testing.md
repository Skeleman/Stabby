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
How many run at once follows free memory and cores, from the last 5 good runs of
the same command in `.git/stabby-checks.csv` (column 9 is `kind:command detail`,
17 the cores a run used on average): their highest peak, their longest run time
and the mean of their cores. A command with no good run is judged by its kind.
A stopped or failed run counts for nothing.
`python -I tools/scripts/slot-replay.py` replays recorded jobs through a rule.

Waiting jobs start in the order they came. A later job goes first only if, by its
record, it ends before the older one could start, or if the older one still has
room at that moment beside it. A running job past its record is taken to need
half its age again. A merge check goes before them all. A job that is started
again joins the end of the queue, so start it once and leave it.

`slot.sh --alone=frame` and `--alone=gpu` run a job with nothing beside it and
hold every later job back, so they are only for frame time and GPU timing.
Pictures, tests and the CPU time of a .NET run go in a plain slot.

## Violations main already has

A world violation that main has for the same seed, size, options and content
files prints as `known on main <commit>` and does not fail `bake`, `gen`,
`sweep` or a check. Anything else fails, a second copy of a known one included.
Failing tests always fail.

- "Main" is the commit the branch grew from (`git merge-base HEAD origin/main`;
  in a merge check, the main being merged into). A violation main has fixed
  since is new again once the branch has merged that main.
- The list is written only by main's own code, in a clean checkout of main
  under the git directory, into `.git/stabby-known/`, with its commit and a
  checksum. An edited file is ignored. `tools/Stabby.Cache/MainList.cs` is the
  one implementation.
- The first job that needs a missing list runs main once for that seed and
  size; every other branch from the same world code reads the result.
- The daily sweeps write the list. A violation main did not have before fails
  the daily once; known ones are listed every day until fixed
  (`stabby known` prints them at any time).
- A branch that edits a world content file is judged without the list.
  `--known 0` turns the rule off; CI uses it.

## Time budgets

Every test has a budget of 10 s, or the ceiling in `tools/scripts/time-budget.txt`
(`budget.sh` reads it). A test or sweep group at 1.5x its budget prints a
`SLOW` line and is logged for a fix card; it never fails the check. Fix the
cause. Do not raise a budget to hide slowness; a new test must fit, or the
commit adds its line and says why. Building a shared world counts as a wait, not
as the time of the test that happens to ask for it first.

The time compared is the smaller of processor time (all threads a test or check
group uses, and the programs it starts) and wall time without waits. A busy
machine stretches only wall time, and work spread over several cores adds only
processor time, so neither makes a line `SLOW` by itself. The line shows the
wall time too.

The only time-based failure is the hang guard: a check with no test, sweep or
Unity log output for 15 minutes (`STABBY_HANG_SEC`) is stopped and fails as `hang`.
A `slot.sh` job that prints nothing for that long, or whose slot another job
frees, is stopped with every process it started; shared build servers stay.

The same guard stops a job as `runaway` once its memory is past 1.5 times its
record and past that record plus a tenth of RAM. The record is the highest peak
of its last 10 good runs. A job with no good run yet may use the free memory it
was let in on. Its output and `.git/stabby-slot.log` give both numbers.

So a job may grow by half from one good run to the next. One that honestly grew
further gets through on the supervisor's word, once, with `STABBY_JOB_GROWN=1` in
front of its command: it waits for half again the most its stopped runs on that
branch reached, may use the free memory it is let in on, and its good end is the
new record.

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
check.sh shows: hits/builds per stage, rebuilds, and needed-world evictions. In
`out/check/`, `worlds.log` gives the build time of every world, small ones by
name (`main-1`), and `wait.log` the time each test spent on the shared gate or on
shared worlds (`WAIT`) and its processor time (`CPU`), both from half a second up.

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

## Worlds for a test

Pick the first of these that shows the fact:

1. `Sandbox`: authored ground without erosion, a few hundred metres to 3 km
   across. Most build in under a second, the cave mounds in two or three.
2. `Mini`: a small world from an authored sketch, run through every real stage.
   The sketch sets land, lift, rain and regions, never the finished feature.
   Share a preset; each builds once per run. A test that reads no objects takes
   `Mini.Ground`, which stops before anything is placed. `Mini.With` tries four
   seeds of one recipe and fails with "PRECONDITION UNMET" when none holds the
   feature. Its condition names the feature, never the test's own assertion.
3. `TestWorlds.Default`: when the fact is about what generation makes by
   itself, a saved and reloaded world, or the cache.
4. A `Want` and its pin: when only a searched seed shows it. Say why in the
   commit message.

Write sizes and limits in metres. `WorldConfig.GameSize` sets the cell size
that ships, and `Sandbox.CellMeters` follows it.

A feature tested on an authored world can vanish from real worlds without a
failing test. The sweep prints "features found in N of M seeds" and the daily
adds a FEATURE WARN line for a feature that no swept seed holds. The daily's 256
and 512 worlds have never held a cave bridge, a cave hall or its pool, a sunken
temple or a crossroads town, so `daily.sh` leaves those out; a game-size sweep
shows them. New discoveries, edit shapes, cave classes and creatures join that
list by themselves; any other feature needs a line in
`WorldChecks.TallyFeatures`.

## Seed pins

No test needs a searched seed today: the last ones moved to small worlds and
boxes on 2026-12-23. The way to add one stays. `TestSeeds` holds each `Want`; a
test reads it with `TestSeeds.Pin` and never hard-codes a seed.
`tests/Stabby.World.Tests/seed-pins.txt` holds the pinned seeds and the output
pin for the current `GeneratorVersion`. check.sh runs `pins.sh --if-stale`
before the tests; run `bash tools/scripts/pins.sh` yourself after a generator
change, `pins.sh <Want>` to recheck one pin, `pins.sh --all` to rescan from
seed 1. Commit the new file.

## Adding a test

1. Put it in a class with `[Trait("Area", "<Area>")]`. `TestImpactTests` fails
   if a test class has none; valid areas are listed there and in `test-impact.txt`.
2. Mark the heaviest tests `[Trait("Tier", "T3")]` so scoped checks can skip them.
3. Read worlds from `Sandbox`, `Mini` or `TestWorlds` (see "Worlds for a
   test"), never mutate them, never pin a fingerprint.
4. Put invariants in `WorldChecks` so the CLI sweep checks them too.
5. Stay inside the budget; add a `time-budget.txt` line only with a reason.
6. Run `check.sh --plan` to confirm your test is selected, then `check.sh`.
