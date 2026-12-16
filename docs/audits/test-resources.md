# Test resource safety audit (2026-12-16, main 7fc50d79)

Read-only. One light reading (no slot): commit limit 76.8 GB, RAM 63.3 GB, free physical 17.8 GB,
free commit 14.8 GB (Win32_OperatingSystem). Free commit was below free physical memory.

## Verdict

Two slots can stay. The admission rule (kind peak, plus the running jobs' remaining growth, plus 10% of RAM)
is sound. What it is fed is not reliable: it reads the wrong memory counter, misses the biggest runs, groups
light and heavy jobs under one kind, and stops tracking jobs whose slot is cut or freed while their children
still run. All of these have narrow fixes (section 7). None of them needs a single slot.

## 1. World paths outside WorldBudget

| Path | Budgeted? | Can exceed budget? |
|---|---|---|
| Prefetch, `TestWorlds.cs:35-39`: 8 threads call `Place` over `Heavy` (three 2048, two 1024, 16x512, 20x256); `SetMinThreads(4 x cores)` | builds go through `Build` -> `WorldBudget.Build("placed")` (`TestWorlds.cs:102`) | Disk loads are not reserved (`TestWorlds.cs:97-101`). Up to 8 placed loads, including about 0.58 GB 2048 files, deserialise at once with no reservation. They are counted only after `Keep`, at the formula size. Yes, by a few GB. |
| Prefetch thread exception | the thread has no try/catch (`TestWorlds.cs:39`) | An OOM or generator exception in prefetch is unhandled on a raw thread, so testhost dies and the run reports "Test Run Aborted". It is not a budget overrun, but it is a failure without a clear label. |
| `WorldCache.Load` (`WorldCache.cs:24-41`) | no | It catches every exception, `OutOfMemoryException` included (`:40`), returns null, and the caller then builds the world fresh. An OOM therefore turns into extra allocation. |
| `TestSeeds.Build` (`TestSeeds.cs:54-60`), used by the `CrystalCave` Want (`:30`) | **no**: direct `WorldGenerator.Generate` (`:56`) plus `Features.Place` | Yes. A 512 generate-and-place runs with no reservation, and the result is then held for the life of the process in the `CaveTests.Gem` static (`CaveTests.cs:37`). |
| `CaveTests.Make` (`CaveTests.cs:39-44`), also used at `:626` and `:704` | world only (`WorldBudget.Generate`) | `TerrainDetail` + `Features.Place` (`:42-43`) run after the reservation has ended, and they are the larger half of "placed". Yes. |
| Unreserved `Features.Place`: `DiscoveryTests.cs:526,939`, `ObjectTests.cs:782`, `WorldFileTests.cs:42,45`, `TestWorldsTests.cs:30`, `PadWorkTests.cs:68` | no | Yes. Each is small at 256, but they run in parallel under xunit (no runner config, so one thread per core: 24). |
| `PassFor` via `Placed.Pass` (`TestWorlds.cs:54,114`) | build reserved | The resulting `ObjectField` holds a second fresh world and detail (`Objects.cs:155-156`) inside a cached `Placed`. That is counted as one `Result`. One user: `DiscoveryTests.cs:98`. |
| `TestWorlds.Fresh`, `Cached(name, ..)`, direct `WorldBudget.Generate` (13 files) | the build is reserved | The held result is not counted after the build ends (`WorldBudget.cs:62`). Many parallel tests holding fresh worlds sit outside `Limit`. |
| Statics `GroundBakeTests.cs:14`, `CreatureTests.cs:227`, `CaveTests.cs:37,632` | no | They are held for the whole process and never counted. |
| Cli sweep (`tools/Stabby.Cli/Program.cs:259,282,297`), run by check.sh `:116` | no; `--jobs` defaults to core count (24) | Each sweep process is capped only by its 24 GB heap limit. check.sh exports that one limit to tests and to both sweeps (`check.sh:35`), so one check can reach about 72 GB of .NET heap plus Unity. The slot's measured peak covers this only if the kind's history includes a run of that shape (see 5 and 7). |
| RuntimeParity mono child (`RuntimeParityTests.cs:110`) | no, size 128 | No: it is tiny. It has no timeout (`:73`), and `mono.exe` is not in the reap regex (`slot-lock.sh:5`). |

The test-process overruns raise OutOfMemoryException inside the 24 GB heap cap. `Limit` is 19.2 GB
(`WorldBudget.cs:23`), which leaves 4.8 GB for everything listed above. Exhausting the machine is a slot-level
problem (section 3).

## 2. Cache versus in-flight accounting

- `Build` gates on `cached + building + need` (`WorldBudget.cs:47-48`), and `Keep` evicts on `cached + building`
  (`:105`). Both terms are counted.
- `cached` uses the formula `Result(size) = size^2*160 + 32 MB` (`:29`), not a measurement. On disk, placed
  worlds are 0.58 GB at 2048 (the formula gives 0.70), 48 MB at 512 (74) and 17 MB at 256 (42). The in-memory
  size, including the `ObjectField` rebuilt on load, is never measured. This is a fixed estimate that can go
  stale.
- `Worlds` and `Full` share one LRU node per (seed, size) (`:99-104`). If `World()` loaded `world-*.bin` and
  `Place()` then loads `placed-*.bin`, `TryAdd` fails (`TestWorlds.cs:99`) and two `GeneratedWorld` copies are
  alive while one is counted.
- Eviction (`:110-119`) only drops the dictionary entry through `TestWorlds.Forget`. A world a test still uses
  stays alive, so nothing is freed unsafely. But `cached` drops while the memory stays, and the next request
  builds or loads a second copy.
- The exception path is safe: `building` is released in `finally` (`:58-63`). A faulted `Lazy` stays in
  `Worlds`/`Full`, though, so one OOM repeats in every later test of that seed.
- Reservations use `Clean` only (`BuildMemory.cs:25`). Today's file has `placed-512` clean 0.76 GB against
  probe 0.90 GB, so 1.2x clean is only 1% above the probe. It also has `world-256` clean 0.46 GB against probe
  0.03 GB, which is contamination. `GC.GetTotalMemory` measures the whole process (`:75`). The only overlap
  counted is with other builds, so cache loads and test allocations inside the window skew the reading in
  either direction. The latest reading replaces the old one (`:34-35`), so one low reading lowers the
  reservation.

## 3. Release, deadlock and starvation

| Event | Slot | Children |
|---|---|---|
| Normal exit, or INT/TERM (trap at `check.sh:36`, `slot.sh:12`) | freed by `free_slot` (`slot-lock.sh:113-118`) | **not stopped.** check.sh runs its phases in the background (`check.sh:165-170`), so a TERM'd check frees its slot while testhost, the sweeps and Unity keep running, uncounted. |
| SIGKILL or taskkill of the owner bash | cut on the next waiter's poll, "its job is gone" (`:57`) | reaped (`:57`) |
| Heartbeat or CPU stall | cut (`:60-63`) | reaped |
| Past the cap: 30 min, or 60 for adhoc, alone and daily (`:43,65`) | cut | **not stopped.** The job runs on outside every slot (`stabby-slot.log` shows a merge cut at its cap on 12-15 21:57). |
| Wait over 90 min | give up, csv reason `lock` (`:104`) | none |

- The first job is admitted with no memory check: the free-memory branches require `n >= 1`
  (`slot-lock.sh:93-96`). Editors and captures outside any slot are covered only by the 10% headroom.
- `free_gb` reads MSYS `MemFree`, which is available physical memory (`:37,95`). The recorder sums working sets
  (`:13,15`). Windows OOM is enforced against the commit limit (76.8 GB here), and free commit was lower than
  free physical memory at the time of reading. A job can therefore be admitted with enough free RAM but not
  enough free commit, and its recorded peak understates its commit.
- No deadlock. Every slot wait polls with a give-up time. In-process waits are timed (`WorldBudget.cs:49`),
  and `builds <= blocked` lets a build through when every running build is parked on a `Lazy` (`:48`).
- Starvation, in-process: there is no FIFO, so a large build (2048) can wait while smaller ones keep fitting.
  The wait is bounded by the size of the suite.
- Starvation, merge: `mwait` blocks new takers (`:73-79,99`), so a merge waits at most one holder's cap
  (60 min behind a daily) and gives up at 90 min. A merge cannot starve. It can still run alongside a cap-cut
  job that is still running (see the table above).

## 4. Shared writes

- `stabby-build-memory.csv` (`BuildMemory.cs:20,62`): every test process rewrites the whole file in place.
  With two jobs, one job's update is lost, and a reader at start-up (`:84-96`) can see a truncated file and fall
  back to the formula. The formula is larger than today's readings, so this is safe for now, but only by
  accident.
- `stabby-checks.csv` and `stabby-slot.log`: `>>` appends from both jobs. MSYS O_APPEND is seek-then-write;
  a short line can rarely be lost. Low risk.
- World cache (`WorldCache.cs:45-57`): written as tmp + `File.Move`. That is atomic and the content is
  keyed, so it is safe. `Prune` (`:151-165`, 8 GB cap) can delete a file another tree is about to load; the
  only cost is a rebuild.
- `out/check/*`, `bin/` and `obj/`: one per tree. The same-tree rule blocks two slot jobs in one tree
  (`slot-lock.sh:88`). A plain `dotnet build` outside slot.sh while the tree's check runs (the tests skill does
  this) clashes on `bin/` and `obj/`.
- Unity Library seed and BurstCache hard links (`check.sh:122-137`): they read main's Library, and are skipped
  while main's Unity is open. Safe.
- Persistent MSBuild and VBCSCompiler nodes are shared, outside every slot, and never reaped.

## 5. Failure labels today

- The csv reason column (column 8): check.sh writes the failed phases (`build lint tests sweep256 sweep512 unity
  probe eol runaway rerun-tests`), plus `runaway-cleared` even on a pass, or `lock`. slot.sh writes the
  command's basename (`dotnet`: 701 rows, `Unity.exe`, `Stabby.Cli.exe`, `bash`, `timeout`) or `lock`
  (`slot.sh:15`). An OOM, a testhost crash and an assertion failure all read `tests` or `dotnet`.
- **A killed or TERM'd job writes no row at all.** The row is written only at the end (`check.sh:226`,
  `slot.sh:15`), so the largest runs, the ones that died of OOM, never enter `kind_peak`. The peak history is
  biased low.
- daily.sh prints `DAILY PASS/FAILED`, the merges since the last pass, `TREND` and `HEADROOM WARN`
  (`daily.sh:42-51`). It gives no class.
- CI (`ci.yml:13,24`, 25 min): no script reads it. Today's main runs are mostly "cancelled". The annotation
  is "exceeded the maximum execution time of 25m0s", so these are timeouts. The 17:36 failure was a sweep with
  3 violations.
- Smallest change: add a column 11, `class`, written by `row()` in both scripts.
  - `infra`: reason `lock`; exit by trap or a code >= 128; or `test.log`/`build.log` matching
    `Test Run Aborted|OutOfMemoryException|being used by another process|MSB302[17]`.
  - `world-check`: any other failure.
  - Empty on a pass.

  daily.sh appends that class to `DAILY FAILED`. merge.sh and daily.sh print `ci-cancelled` when
  `gh run list -b main -L 1` shows `cancelled`.

## 6. Growth across runs

- In one process, the LRU bounds only what it counts. Several things are retained for the life of the process
  and never evicted: the four test statics (section 1), `Placed.pass` worlds, duplicate world copies (section
  2), faulted `Lazy` entries, and the `BuildMemory` and `Shapes` tables (both small). Nothing grows without
  bound between repeated `World()` calls.
- Across back-to-back checks, each test run is a new process, so no heap carries over. Things that do carry
  over:
  - children left running after a TERM or a cap cut (section 3)
  - MSBuild and VBCSCompiler nodes
  - the disk world cache (8 GB cap, 3-day age)
  - csv and log files (5.5k and 10k lines, which is negligible)

## 7. Minimum fixes, smallest first

1. `slot-lock.sh` `free_slot`: call `reap "$lock" "$ROOT"` before `rm`, so no job's children outlive its slot.
2. `slot-lock.sh:65`: reap before a cap cut, as the stall path does.
3. `check.sh:29`: set `kind=check-$mode`, so a full check is not admitted on scoped-check peaks.
   `slot.sh:8`: append `-test` or `-sweep` from the command.
4. `BuildMemory.cs:25`: reserve `Need(max(Clean, Probe))`.
5. `BuildMemory.cs:62`: write to a tmp file then `File.Move`, re-reading and keeping the max per key, so two
   test processes do not lose or tear the file.
6. `TestWorlds.cs:39`: wrap the prefetch loop body in try/catch, so a prefetch failure cannot abort testhost.
7. `check.sh:36` and `slot.sh:12`: write the csv row from the EXIT trap (reason `killed`) when no row was
   written, so killed runs' peaks count.
8. `slot-lock.sh:37,95` and `:13,15`: admit on min(free physical, free commit), the latter from
   `Win32_OperatingSystem.FreeVirtualMemory`, and record `PrivatePageCount` instead of `WorkingSetSize`.
9. `TestSeeds.cs:56` and `CaveTests.cs:42-43`: wrap the generate-and-place in
   `WorldBudget.Build(size, "placed", ..)`.
10. `check.sh:30`, `slot.sh:9` and `daily.sh:49`: add the failure `class` column and print it (section 5).
11. `WorldBudget.cs:29`: replace `Result(size)` with a retained size measured per key in BuildMemory (heap
    after a settled build minus before), and count `Fresh` and `Pass` holdings. This is the largest change.
