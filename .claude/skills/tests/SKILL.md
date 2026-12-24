---
name: tests
description: What Stabby's tests cover, how to run them, and how to add new ones while keeping the suite fast and deterministic. Use when adding, changing or debugging tests in tests/Stabby.World.Tests.
---

# Tests

Running checks, caches, the needs manifest and WorldGuard: see docs/testing.md.

Run (Release, after a build):
```
dotnet build -c Release -v q
bash tools/scripts/slot.sh dotnet test -c Release --no-build
bash tools/scripts/slot.sh dotnet test -c Release --no-build --filter CachedWorldsMatchFresh
```

`tests/Stabby.World.Tests/WorldTests.cs` covers:
- **Seed sweep** - seeds 1-20 pass every `WorldChecks` invariant; at merge `check.sh`
  sweeps 6 seeds at 256 and 2 at 512 ending at `TestWorlds.DefaultSeed`
  with the same checks; a lane check sweeps the default seed alone at each
  size (daily.sh: 25 and 5, of which 10 and 2 are new seeds chosen by date
  above 1000, from `sweep-seeds.sh`; a violation prints `seed N size M`); the
  game ships one landmass.
- **Determinism** - same seed gives the same `Fingerprint()`, different seeds
  differ; an edited sketch saved and reloaded gives the same world.
- **Authored edits** honoured; `--rain` terrain stage skips climate and biomes.
- **Physical sanity** - rain shadows behind ranges; worlds have rivers, lakes
  and mountains.
- **Content** - biomes load and match their schema.
- **Architecture** - Stabby.World has no engine, file, console or JSON references.

Rules:
- Read full worlds through `TestWorlds`: `World(seed, size)` and
  `Get(seed, size)` (world, detail, edits, object field) are shared by every
  test class from an LRU under one byte budget shared with in-flight builds
  (STABBY_TEST_WORLDS in GB, default 80% of the heap cap, at least 4 and at most 20; slot.sh sets the cap from STABBY_TEST_HEAP_GB (24) and check.sh picks it from free memory (24 when free RAM covers its kind's full-speed peak plus headroom, else free minus 2 GB and headroom, at least 8, with Unity and sweeps run after the tests; `memory:` line, kind suffix -reduced and heap column in stabby-checks.csv), else min(free RAM - 8, 20); a build reserves a fifth over the latest clean peak for its kind and size (world or placed), from BuildMemory's stabby-build-memory.csv in the git common dir, kept across code changes, else 1 GB plus 1 GB per 1024 cells of side; a peak is sampled heap growth and counts only when no other build overlapped it; check.sh --probe (daily.sh runs it) builds each kind and size alone, and only those readings feed its top-5 list and the lines for builds that grew over 20%); a cached world is charged its measured
  size, walked once per kind and size (`footprint` lines in builds.log); evicted worlds
  reload from the world cache. Call `WorldBudget.Generate`, never
  `WorldGenerator.Generate`, so each build reserves its scratch first. Don't keep worlds in test-class statics; ask TestWorlds again. Never mutate them; use
  `TestWorlds.Fresh` for a world you change or a determinism check. Build a
  new `ObjectField` from the shared parts when a test records deltas.
- `needs.txt` lists the worlds each test reads (from a full run). The LRU never
  evicts a listed world while a test that needs it is still to run, unless
  nothing else can make room (`needed worlds evicted` in the builds line).
  `check.sh "" --full` prints `needs: manifest stale` when tests read other
  worlds; copy the file it names. `STABBY_TEST_PREFETCH=1` builds the listed
  cold worlds up front; it is off by default.
- Never search seeds for a feature. Test a rule by calling its deciding code
  on hand-built input; a feature only the pipeline makes comes from a box or a
  small world (see Adding a case). A seed is only for a fact about what
  generation makes by itself, with the reason in the commit message: add a
  `Want` (feature test, size) to `TestSeeds` and read its world with
  `TestSeeds.Pin`; never hard-code a seed. Seeds resolve themselves:
  `seed-pins.txt` holds the first hit per Want for the current
  `GeneratorVersion`. Tests never scan: a stale or missing pin fails with a
  message naming `tools/scripts/pins.sh`. `pins.sh` (slot-held) refreshes
  the file: the size groups scan side by side (WorldBudget gates memory); one
  shared scan per size first rebuilds the previous generator's
  pinned seeds (a Want keeps its old seed while it holds), then searches
  seeds from 1 only for Wants still open, stopping at their first hits; it
  logs time, heap and `WARN` lines for far moves to `pins.log`, plus a
  `FRAGILE` warning (never a failure) for a pin in the last quarter of
  `Last[size]` or the only hit of a fully scanned range. `check.sh`
  runs `pins.sh --if-stale` before the tests when the header names another
  generator or a Want is unpinned at its size, and prints its `pins:` line; the 512
  sweep waits for it so the two never compete for memory.
  Each moved or unfound pin gets a `MOVE` line in pins.log with old and new seed,
  generators and a reason; a move is evidence to review, not an acceptance.
  Pin() and SeedOf() throw `PreconditionUnmet` ("PRECONDITION UNMET: ..."), still a
  failure; a failed check prints `failures:` by class (fixture, behaviour, invariant,
  infra, unclassified) from `fail-classes.sh`, which reads out/check/tests.trx.
  Every check row is archived with its class lines, step summaries, tests.trx and any
  hang or slot-cut cause (memory and process snapshot) under
  `.git/stabby-check-runs` (newest 200, 14 days) by `check-archive.sh`.
  Commit the updated `seed-pins.txt`. `pins.sh <Want>` rechecks a pin that
  lost its feature under the same generator; `pins.sh --all` forgets every
  pin and rescans.
- Smaller worlds: `Cfg(seed, size)` scales cells (`60 * 512 / size` m) so the
  world keeps its ~30 km span. Only go larger when a test needs detail.
- Invariants belong in `WorldChecks`, not in test asserts; tests call
  `WorldChecks.Run` so the CLI sweep checks the same thing.
- Never pin a fingerprint value. Compare two runs instead; pinned hashes
  break on every intended GeneratorVersion bump.
- No `System.Random`, wall clock or file order dependence in tests.
- Keep the suite under about a minute; a slow test is a bug.

## Adding a case

Extend an existing test with the same setup first: another assert, `InlineData`
row or entry in its loop. Add a test method only when the case needs a different
setup or area tag, and give the reason in the commit message. Its world is the
first of these that can show the case: a `Sandbox` box (one shaped tile), a
`Mini` world (a small island from an authored sketch; `Mini.With` names what the
test needs and tries its four seeds), then a seed.
A branch folds its own tests before it merges and reports its net count.

## Scope

A test builds only what it asserts. Place solids only when it checks solids,
only the chunks under the thing it checks, and look up neighbours through
`EditGrid` or chunk bins instead of scanning every edit or object. Before
handing back a generation change, run the sweep groups it touches (`check.sh`
sweeps) as well as its own tests, so a group budget breaks in the lane, not
at merge.

## Time budgets

Every test has a budget (CLAUDE.md rule 14): 10 s, or the ceiling its line in
`tools/scripts/time-budget.txt` gives (`test Class.Method seconds reason`).
Processor time counts, or wall time without waits where that is smaller.
Sweep check groups have a per-seed median and max in ms there too
(`sweep size group median max reason`). `check.sh` runs `budget.sh`: a SLOW
line (name, time, budget) at 1.5x a budget (unlisted tests: over 10 s) is
logged for a fix card and never fails the check; only a hang (no log output
for 15 min) does. A new test or check must fit its budget,
or the change adds or raises its line and says why in the commit message.
Expensive invariants go in sweep check groups, not per-seed tests.
