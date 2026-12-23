# Test architecture audit (2026-12-17, main 673700d9)

Read-only audit. Builds on [test-resources](test-resources.md),
[test-stages](test-stages.md) and [test-redundancy](test-redundancy.md) and
does not repeat them. The outside review is treated as advice. Each point is
judged against the code, and the doc says where today's system already covers it.

Evidence: code refs are file:line on 673700d9. Logs come from
`stabby-checks.csv`, `out/check` in main (merge check 16:11) and the
in-progress b/natural-first `worlds.log`/`pins.log`, plus a listing of the
cache directory. **CONFIRMED** means seen in code and in a log or file.
**HYPOTHESIS** means the code allows it but no log shows it yet.

## 1. Pipeline today

```
check.sh [filter] [--merge|--full]
 |- impact(): changed files -> test-impact.txt (Area / class)      check.sh:79-107
 |            unmapped src|content|tests|Cli -> ALL (:89), build files -> fallback (:90)
 |          sweep-impact.txt -> sweep groups / "skin"
 |- slot-lock.sh take (kind peak, min(free phys, free commit), merge alone)
 |- dotnet build (once)
 |- parallel, hang guard 900 s on log growth (:183-193)
 |   |- lint
 |   |- dotnet test (filter)  STABBY_TEST_PREFETCH = all-tests? (:123)
 |   |    testhost process
 |   |     |- Prefetch: 8 raw threads over Heavy + TestSeeds.Worlds()  TestWorlds.cs:23-38
 |   |     |- per test: Sandbox.X()  ---------------------------------> per-instance world
 |   |     |            TestWorlds.World/Rock/Get/Placed(seed,size)
 |   |     |              Lazy<> per (seed,size) per stage              TestWorlds.cs:107-158
 |   |     |              WorldCache.Has/Load (disk, key = SHA256)     WorldCache.cs:25-61,166-185
 |   |     |              miss -> WorldBudget.Build (Gate, Result, Scratch)  WorldBudget.cs:36-64
 |   |     |                      -> Features.Rock / Place -> Save -> Keep (LRU, Forget)
 |   |     |            TestSeeds.<Want>.Seed -> seed-pins.txt, else Scan  TestSeeds.cs:97-240
 |   |     |- assert (WorldChecks.Run or local asserts)
 |   |     '- release: LRU EvictOne -> TestWorlds.Forget (WorldBudget.cs:110-119)
 |   |- Cli sweep 256 (6 seeds at merge)  separate process, no cache (:135)
 |   |- Cli sweep 512 (2 seeds at merge)  separate process, no cache
 |   '- Unity compile / run
 |- budget.sh (BUDGET / RUNAWAY), worlds + waits summary (:127-128)
 '- stabby-checks.csv row; full pass recorded per tree (:225-231)
merge.sh: waits for quiet (:29-31), skips if tree passed (:36), check.sh "" --merge (:37)
slot.sh <cmd>: slot only, no hang guard, class world-check on any rc<128 (slot.sh:15)
```

## 2. Where the time went (CONFIRMED)

| Run | Wall | Detail |
|---|---|---|
| main merge 16:11 | 179 s | tests 93 s (613 cases, 20 worlds, all loads, 0 s gen, 28 waits / 34 s); sweep 256 173 s; 512 169 s; Unity 28 s |
| merges 12-15 / 12-16 / 12-17 | avg 610 / 1481 / 783 s | max 1942 / 3491 / 2291 s; last three warm 189 / 179 / 140 s |
| merge waits 12-17 | 2870 s, 3245 s | a merge waits for every slot to clear (slot-lock.sh:99-100) |
| scoped checks since 12-15 | 145 runs, avg 634 s | 68 over 600 s; avg wait 74 s |
| natural-first pin scan | 1231 s | `generator 418 scan at 512 ... 5 worlds, heap 0.0 -> peak 24.0 GB` |
| natural-first ad-hoc slot.sh | 10 831 s | held slot 17:52 to 20:53, peak 21.9 GB; two same-tree waiters gave up after 90 min each |

With a warm cache, **the sweeps are the merge critical path** (about 170 s
against 93 s for tests). With a cold cache, generation and pin scans dominate.

## 3. Bottlenecks and failure modes

### 3a. CONFIRMED

| # | Topic | Finding | Refs / example |
|---|---|---|---|
| C1 | Over-broad invalidation | Every stage key hashes GeneratorVersion and **all** content/* files. The test infra files are hashed in too. Ground and rock are rebuilt for a placed-only change. | WorldCache.cs:166-185 (:170 content, :172 infra, :176 GV). `817CC…-rock-1-2048.bin` and `C80FF…-rock-1-2048.bin` differ in 62 bytes (header only); 0.6 GB each |
| C2 | Data held too long / cap churn | The cache dir is 9.9 GB, 187 files over about 10 key generations, against an 8 GB cap. Prune runs once per process, by write time, as a single pool. | WorldCache.cs:14,48-61,187-201 |
| C3 | Pin rescans inside the test run | A GV bump marks every pin old (header mismatch) and the first Want triggers a parallel Scan at the heap cap. This is unrelated work for whichever test asks first. | TestSeeds.cs:97-112,178-191,206-240; pins.log 1231 s, `WARN pin Overhangs moved 1 -> 40 at 512` |
| C4 | Child survives / slot hold | slot.sh has no hang guard. The CPU-progress cut sees GC thrash as progress, so a 3 h hold went uncut, and the waiters' 90-min give-up (slot-lock.sh:114) fired twice. | slot.sh (16 lines); slot-lock.sh:54,70-74; csv rows 19:22, 20:52 |
| C5 | Duplicate builds in one run | `place 2@1024` ran twice (34.7 s, 124.4 s); `place 2@256`, `place 6@256` and `load-rock 10@2048` ran twice. The cause is listed as H1/H2. | natural-first worlds.log |
| C6 | Duplicate build by design | PassFor rebuilds a Fresh world plus Place to get the pass record. | TestWorlds.cs:168-173 |
| C7 | Sweep shares nothing | The Cli sweep is a separate process with no cache. It regenerates 8-13@256 and 12-13@512; 13@256 is also the test default seed. | check.sh:135; sweep median 77 s/seed features |
| C8 | Unrelated waits | A merge waits for all slots (54 min on 12-17). merge.sh's quiet wait counts any test process on the machine. | slot-lock.sh:99-100; merge.sh:29-31 |
| C9 | OOM becomes a rebuild | Load catches every exception, including OutOfMemory, and returns null, so the caller builds Fresh, at a higher peak. A faulted `Lazy` caches its exception for the rest of the run. | WorldCache.cs:25-44 (:43); TestWorlds.cs:134-148 |
| C10 | Ground miss loads rock | A ground miss deserialises the whole rock entry and keeps only W. | TestWorlds.cs:94-103 |
| C11 | Work outside the budget | Cache loads are not reserved; Fresh results are not counted after the build; TestSeeds direct Generate+Place; PassFor; Cli sweeps; prefetch threads are raw threads. | WorldBudget.cs:36-64 vs TestWorlds.cs:71-72,94-148,168-173; TestSeeds.cs:316-318 |
| C12 | Wrong failure class | slot.sh classes any rc<128 as `world-check`: 123 `world-check dotnet` rows since 12-15, including build and infra failures. | slot.sh:15 |
| C13 | Stage building too much | Several placed tests need only one feature family but build the whole placed stage. Examples in budget.out: HallsBuildAtFullSize 80 s, SunkenTemples 71 s, DungeonLinkTests.RebuiltFieldKeepsLinkEdits 69 s. | test-redundancy.md has the per-Area list |
| C14 | Liveness over memory | `builds<=blocked` lets a build pass the Limit while others are parked. There is no deadlock, but the peak can exceed Limit by one build. | WorldBudget.cs:48 |
| C15 | Reap misses mono | The reap regex leaves out mono / Unity child processes other than Unity.exe. | slot-lock.sh:5 |

### 3b. HYPOTHESIS

| # | Topic | Hypothesis | What would confirm it |
|---|---|---|---|
| H1 | Duplicate builds (C5) | LRU EvictOne calls Forget, and a later test asks again and rebuilds. | worlds.log line `evict` before the second `place` of the same key |
| H2 | Duplicate builds (C5) | Prune in another process deletes between Has and Load, so the load fails and Make runs. | `load failed` log line; Has/Load race window at TestWorlds.cs:134-148 |
| H3 | Rock duplicates | A `Worlds.TryAdd` loss leaves two rock copies alive until GC. | TestWorlds.cs:118; heap snapshot |
| H4 | Stale hit via loader-only types | A type built only by the content loader, not reached from stage roots, can change behaviour without changing the key. The ExternalIndex hash at load and CachedWorldsMatchFresh (merge) / PlacedWorldsMatchFresh (daily) catch this today. | a mutation test: edit such a type and check the key |
| H5 | Stale hit across assemblies | Non-Stabby assemblies are not walked; only the runtime version is hashed. Stabby.World has no package refs today, so the risk is latent. | add a package ref |
| H6 | Prefetch competes | 8 raw threads plus a thread-pool minimum of 4x cores compete with the first tests for memory and CPU, and work outside the budget. | A/B (section 7); **not measured** in this card because 7 checks were running |
| H7 | Timeout keeps work alive | When xunit times a test out, its `Lazy` build continues and keeps its reservation until done. There is no CancellationToken in Build. | WorldBudget.cs:36-64 has no token |

### 3c. Checked and clean

- **Deadlock / lock order.** There is one gate (WorldBudget), and Lazy values do not take the gate while holding another lock. The slot lock is per process. No cycle was found.
- **CodeReach blind spots.**
  - No reflection, Activator or environment reads in src/Stabby.World, and no mutable public statics.
  - Delegates are covered (ldftn, CodeReach.cs:142-150), and so are virtual methods of reached types (:97).
  - Const literals are part of the type shape (:37-46).
  - Content json is covered by the all-content hash (C1 is the price of that).
- **Unmapped files fail safe** (section 6).
- **Shared-world mutation.** The three `Height[...] =` writes go to a Sandbox (ChunkTests.cs:44 via `Isle`), a hand-built world (LakeSiltTests.cs:69-82) and `TestWorlds.Fresh` (WorldTests.cs:77-83). No test writes to a shared world. The rule is enforced by convention only (the tests skill).

## 4. Sandbox isolation

| Fixture | Shared? | Mutable? | Today |
|---|---|---|---|
| `Sandbox.*` (12 shapes) | no, one per test | yes | safe |
| `TestWorlds.Fresh` | no | yes | safe; costs a full build each time |
| `TestWorlds.World/Rock/Get/Placed` | yes, per process | arrays are writable | convention only; nothing writes today (3c) |
| Disk cache entries | yes, across processes | no (tmp + Move) | safe |

Recommendations:
- Keep shared worlds immutable by convention, and add a cheap guard: hash `Height` and `Edits` of each shared world at release in Debug builds and fail on change. Do not add read-only wrappers, because they cost the hot path.
- Do not add copy-on-write overlays. No test needs one: tests that mutate already use Sandbox or Fresh.
- Whole-world tests that could still move to sandboxes: test-redundancy.md lists them (Caves 20 candidates, about 2190 s CPU cold, then Objects, Water and Towns). The stage-share / sandbox-2 lanes are moving them. This card does not add to that list.

## 5. Resource accounting

| Path | Budgeted? | Note |
|---|---|---|
| Build of a stage | yes | Gate + Result + Scratch |
| In-flight builds count | yes | `builds`, capped by Limit, except C14 |
| Cache load | **no** | Result size is not reserved before Load (C11) |
| Retained entries | yes | Keep/LRU; Fresh results after the build: **no** |
| Temp allocations in Place | partly | Scratch estimate; a Settled temp ObjectField is not counted separately |
| Pin Scan | partly | goes through Place, but its batch parallelism multiplies the peak |
| TestSeeds direct Generate | **no** | TestSeeds.cs:316-318 |
| Prefetch threads | via Build only | the threads and the thread-pool minimum are outside any limit |
| dotnet build, testhost, Cli sweeps, Unity | slot-level only | kind peak from the last 5 runs (slot-lock.sh:45) |

- **Working set.** The memory log records working set, heap and committed (WorldBudget.cs:121-134). slot-lock records cpeak via PrivatePageCount. Admission uses min(free physical, free commit). Working set is measured, but the in-process limit is heap only (WorldBudget.cs:18-27).
- **Cancellation.** There is none in-process (H7). The slot-level cuts are heartbeat, CPU idle and the check.sh hang guard. slot.sh has no hang guard (C4).
- **Explained waits.** WaitLog names the key and the wait time. It does not name the holder. The slot log names each holder's tree, mode, pid and age.
- **Prefetch and thread-pool minimum.** Not measured (machine busy). Prefetch helps only a cold full run, which today means only merges after a GV bump. Recommendation: **default off**, and turn it on only when a manifest (section 9) lists cold artifacts. Keep the thread-pool minimum, but only during prefetch.

## 6. Change impact (fail safe)

`check.sh --plan` with `STABBY_PLAN_FILES` (run in this card):

| File | Plan |
|---|---|
| `src/Stabby.World/NewThing.cs` (unmapped) | all tests except RuntimeParity, all sweeps, unity |
| `content/new.json` (unmapped) | all tests, all sweeps |
| `docs/x.md` | Lint only |
| `unity/Assets/Foo.shader` | ChunkZip, Lint, PoolSize tests + unity |
| `tools/scripts/slot-lock.sh` | Lint, TestImpactTests, Area=Tools |

Code paths under src, content, tests and Cli fail safe to ALL (check.sh:89). Build files go to the fallback (:90). Paths outside those folders add nothing, which is correct for docs. Merge and daily ignore impact. No change is needed.

## 7. Tiers by resource cost

| Tier | Builds | Today | Run in |
|---|---|---|---|
| T0 unit | nothing or tiny arrays | Content, Tools, Sky, much of Mesh/Materials, LakeSilt | every check |
| T1 sandbox | `Sandbox.*` 128-256 cells | 55 call sites in 12 files | every check |
| T2 staged | cached ground / rock / placed at 256-512 | most Area tests (placed: 79 sites in 28 files) | impacted Areas |
| T3 large | 1024-2048 placed, Fresh, Scan | Heavy list, Halls, FourKCells, SunkenTemples | impacted Areas at merge; candidates for daily |
| T4 world validation | Cli sweeps 6+2 / 25+5, Category=Daily, *MatchFresh | sweeps, PlacedWorldsMatchFresh | merge (sweeps), daily |

Areas are about *what* a test covers, and tiers are about *what it costs*. A trait `Tier=T3` would let a lane check skip T3 when the diff does not touch the generator. Today only Daily and Sweep (2 traits) mark cost.

## 8. Declared-dependency planner: verdict

Today's model is on-demand: a `Lazy` per (stage, seed, size), the disk cache and LRU. It **already gets most of the dedupe benefit**. The 16:11 merge check built 0 worlds and loaded 20. The remaining waste does not come from missing a plan. It comes from:
- over-broad keys (C1)
- pin scans in the run (C3)
- eviction rebuilds (H1)
- the sweep not sharing (C7)

A full planner (a DAG of jobs, scheduler, per-test resource claims) would cost a lot, duplicate WorldBudget, and only help cold runs.

**Proposal (small).** A static `Needs` manifest built from the existing call sites: `TestSeeds` Wants plus the `Heavy` list, emitted by a `--needs` test listing. It is used for three things only:
1. Resolve pins before the run (`tools/scripts/pins.sh`, slot-held, logged), never inside a test.
2. Prefetch exactly the cold keys, or nothing when all of them hit.
3. Pin the needed keys in LRU so Forget never rebuilds them in the same run (H1).

There is no scheduler, and tests still call TestWorlds on demand.

## 9. Stage granularity inside placed

`Features.Placed()` order today (Features.cs:1542-1559 and onward):
1. **Settled.** A temporary ObjectField gives TownPlans and CalmVentSites, then slabs are removed under towns. Natural output depends on man-made here.
2. ObjectField, QuicksandPools.
3. Boulders, springs, bog/quicksand, oases, dens, dungeons.
4. Discoveries, Roads, Tunnels (bores added to graphs).
5. DungeonLinks.
6. Brooks.

b/natural-first (3g) reorders this to natural, then man-made. It does not add a cache stage.

Placed-stage test files, by man-made references (grep, approximate):

| Group | Files (tests) | Needs |
|---|---|---|
| natural only | CarvedMesh 9, DensityBudget 1, ObjectRegion 3, WaterQuery 3 | natural stage |
| mostly natural | Creature 27, World 16, part of Cave 36, part of Object 33 | natural for perhaps half |
| man-made | Discovery 31, Road 7, Town 15, Inn 8, Stair 5, Structure 6, People 2, Household 1, Shed 1 | full placed |

| Split | Pays? | Why |
|---|---|---|
| **natural / man-made** after 3g | **yes** | About 16 tests need natural only, and perhaps 40-50 more are mostly natural. A natural entry survives town, road and discovery changes, which are the most frequent edits. The cost is one more cache entry per key (natural + placed). Place timing split not measured; at 512 placed takes 100-130 s. |
| cave features vs surface natural | no | Brooks and links run after dungeons, and cave tests often read surface springs. The extra key adds little. |
| settlements vs infrastructure | **no** | Towns, discoveries, roads, tunnels and links are coupled through ObjectField and graphs. Splitting them would mean serialising intermediate graphs. |
| per-feature stages | no | Fragmentation: N keys x seeds x sizes, more cache churn. |

Only add the natural entry once 3g removes the Settled back-dependency. Until then natural is not a prefix of placed.

## 10. Observability

| Wanted | Today | Gap |
|---|---|---|
| tests selected / skipped + reason | `--plan` prints the filter | no per-test reason; no skipped count in csv |
| artifacts per stage, hits / misses | worlds.log lines; summary at check.sh:127 | no per-stage hit/miss counts; **no rebuild reason** (evict / load-failed / new key) |
| peak working set + heap | memory log (ws, heap, committed); csv peak, cpeak | not in the csv per run for testhost alone |
| max concurrent builds / tests | not recorded | add `builds max` to the summary |
| queue and dependency waits | WaitLog total + top; csv `wait` (slot) | the holder is not named for in-process waits |
| timeouts / cancellations | csv reason `killed`, `cut` | in-process test timeouts not counted |
| failures by category | csv `class` | C12 misclasses; no assertion / infra / OOM split |

The fix is one summary block in check.sh output plus 4 new csv columns: `hits`, `builds`, `rebuilds`, `class` fixed. Do not add a dashboard.

## 11. Target architecture

- **Keys.** Each stage is keyed by its CodeReach roots plus only the content files that stage reads, plus its own stage version. Ground and rock survive placed-only changes. GeneratorVersion stays the shipped-world version and leaves test keys.
- **Pins.** Resolved before the run by a slot-held script. A test that finds a stale pin fails fast with "run pins.sh". It never scans.
- **Needs manifest** (section 8). Used for pin resolution, exact prefetch and LRU pinning.
- **Budget.** Loads reserve Result before deserialising. Fresh results count until released. An OOM in Load is rethrown, not turned into a rebuild. Build takes a CancellationToken from the test timeout.
- **Sweep.** The merge sweep reads the same disk cache read-only for ground and rock, so it does not regenerate what tests just loaded.
- **Slots.** slot.sh gets the same hang guard as check.sh. The stall cut uses a heap-growth or GC-time signal, not only CPU. A merge takes the next free slot and does not drain the others.
- **Tiers.** A `Tier` trait. Lane checks skip T3 unless the diff maps to the generator.
- **Natural stage** after 3g.

## 12. Migration plan (ordered cards)

Each card is test-infra only (never mixed with worldgen). Coverage stays the same: same tests, seeds and assertions.

| # | Card | Size | Validates by |
|---|---|---|---|
| 1 | **Per-stage cache keys.** Drop GV and all-content from ground and rock keys; each stage hashes its own content subset and stage version. Keep CachedWorldsMatchFresh at merge. | M | a placed-only GV bump hits ground and rock; MatchFresh passes |
| 2 | **slot.sh hang guard + stall signal**: reuse check.sh's guard; add GC/heap-growth to the CPU cut; fix slot.sh:15 class | S | replay a thrash job: cut under 15 min; csv class correct |
| 3 | **Pins out of the run**: `pins.sh` (slot-held), tests fail fast on stale pins | M | GV bump: pins.sh time logged once; test run does no Scan |
| 4 | **Budget gaps**: reserve on Load, count Fresh, rethrow OOM in Load, cancellation token | M | memory log peak <= Limit + one Result; OOM shows as a failure, not a rebuild |
| 5 | **Rebuild reasons + summary** (section 10) | S | every second build of a key names a reason |
| 6 | **Needs manifest + LRU pin + exact prefetch**; prefetch off by default | M | 0 duplicate builds per key in a cold full run |
| 7 | **Sweep reads the cache** (ground and rock, read-only) | S | merge sweep 256 time drops; sweep results identical |
| 8 | **Merge admission**: take the next slot instead of draining | S | merge wait < 10 min with 2 lanes active |
| 9 | **Tier trait** + lane-check skip of T3 | S | `--plan` shows tiers; merge still runs all |
| 10 | **Natural cache stage** (after 3g lands) | M | natural-only tests survive a town edit without rebuild |
| 11 | Debug-only shared-world mutation guard (section 4) | S | a planted write fails |

Cards 1-3 address the three largest confirmed costs and do not depend on each other.

## 13. Validation plan (old vs new)

- Use the same commit, the same filter (all tests), the same seeds and assertions, and run both in one plain `slot.sh` job. Compare the CPU time, which other jobs change least.
- Runs: cold (cache dir empty) and warm, each for old and new; plus "GV bump placed-only" for card 1.
- Record:
  - wall and generation seconds
  - unique artifacts built, duplicates (same key built twice), hit rate
  - peak working set, heap and commit
  - wait total and max
  - timeouts and failures by class
- Rules:
  - A cancelled or cut run is never a pass.
  - An assertion failure is never retried; it fails the comparison.
  - Pass counts must match exactly.

## 14. NOT-do list

| Do not | Why |
|---|---|
| weaken or loosen assertions to save time | coverage is the point; move a test to a cheaper fixture instead |
| build a test-only generator or fake stages | tests would stop testing the shipped generator |
| bypass the budget or the manifest for expensive work | C11 shows unbudgeted paths are where OOM comes from |
| add unaccounted background work (more prefetch threads, warmers) | H6; it competes with the first tests |
| trust a cache hit without a guard | keep CachedWorldsMatchFresh at merge and PlacedWorldsMatchFresh daily |
| share mutable worlds without isolation | Sandbox or Fresh exist; the shared ones stay read-only |
| split placed beyond natural / man-made, or build a generic job/DAG framework | section 8-9: little gain, more keys, more code |
| raise concurrency (more slots, more test threads) before cards 2 and 4 land | the resource model must be reliable first |
| mix worldgen and test-infra changes in one card | a GV bump hides whether the infra change helped |
| raise caps or budgets to make a slow check pass | fix causes (memory: check time target) |
| retry failing tests automatically | hides real nondeterminism |

## 15. How-to doc outline (docs/testing.md, a later card)

1. **Adding a test.** Pick the tier (T0-T4) and the Area trait; time budget rule 14; put invariants in WorldChecks.
2. **Choosing a fixture.** Sandbox shapes, then ground, rock, natural (later) and placed; Fresh only when mutating.
3. **Declaring needs.** TestSeeds Wants; adding a Want; pins.sh; never pin a fingerprint.
4. **Making a sandbox.** Sandbox.cs builders, cell size, carving one feature.
5. **How the artifact cache works.** Keys, CodeReach, content subset, read-only merge mode, prune, MatchFresh guards.
6. **Reading a check.** The summary block, worlds.log, wait log, csv columns, failure classes.
7. **Running heavy jobs.** slot.sh, `--alone`, merge rules.
