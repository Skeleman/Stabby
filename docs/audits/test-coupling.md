# Test coupling audit (2026-12-19, main cc79dbc8)

Read-only audit of how tests depend on generated worlds, for Zach's review
before broad test changes. No Want, pin or assertion changed with it.
**CONFIRMED** means seen in code (file:line on cc79dbc8) or in a log.
**HYPOTHESIS** means plausible from the code but not yet shown by a run.
Sources: `tests/Stabby.World.Tests`, `.git/stabby-checks.csv`, `git log
--since 12-10`, `out/check` logs, `tools/Stabby.Cli/Program.cs` Sweep.

## 1. Inventory

Class: **A** sandbox or unit, **B** world invariant, **C** distribution
(rate over a seed sample), **D** scenario (pinned seed with a declared Want).

| Group | Needs | Declared? | Stages | Sandbox could replace? | Class |
|---|---|---|---|---|---|
| CaveTests Want pins (falls, pools, ice, lava, lights) | one cave feature | Want, gaps in 2.1 | rock, caves, cave objects | partly; Branched, Bridged, Sunk, Sprung, Molten already Sandbox | D |
| CaveTests Pins aggregates (ChamberPools, ObjectsAreCommon, LightsAreSporadic, LargeDripstone) | rates over the union of unrelated pins | assumed | caves, objects | no | C run as D |
| CaveTests.SeedsGrowEveryClass | every cave class in the union | assumed ("chamber" has no Want) | caves | no | D |
| CarvedMeshTests (MazeSeed x7) | a labyrinth | Want | caves, meshing | yes, Sandbox labyrinth | A |
| DiscoveryTests pinned kinds | one kind present | Want | sites, objects | no, siting is the point | D |
| DiscoveryTests NotEmpty on Default (Monuments, GreatMushrooms, BurntCamps, Watchtowers) | kind on seed 13 | assumed | sites, biomes | no | D, undeclared |
| DiscoveryTests seeds 1-4 loops (rings, camps, springs InRange 3-4, geysers, bog pools over 6) | worlds-with-kind >= N | assumed | sites, climate, geology | no | C on 4 seeds |
| DiscoveryTests.FeaturePassSitesStayValid | 28 kinds over seeds 1-4 + wreck | 1 of 28 declared | all | no | D, undeclared |
| Volcano, OldLava | fresh lava and ash cells | Want, looser than test | sketch, erosion, biomes | no | D |
| ObjectTests per shape (Butte, Cenotes, SlotCanyon) | one edit | Want | rock features | yes for shape and mesh asserts | D, could be A |
| ObjectTests on Default (SeaStacks arches, Tors, RiverBanks every id) | presence on seed 13 | assumed | rock, coast, hydrology | partly | D, undeclared |
| TownTests pinned (MineTown, DistrictsFollowTheLand, CraftQuarter, HillsideRows) | town traits | Want, gaps in 2.1 | sites, roads, towns | partly; Hamlets use Sandbox.Town | D |
| TownTests on Default / Get(3) (plans >= 4, landmark) | counts | assumed | towns | layout asserts yes | D, undeclared |
| HillsideLanes | slope lanes | Sandbox.Town 1-32 | towns | already | A |
| Road, Inn, Structure counts on Default | counts > N on seed 13 | assumed | roads, structures | no | C on 1 seed |
| Household / People on Default | population traits | assumed | people | yes with a fixture town | D, could be A |
| GeoFields on Default (every rock kind, veins, forest zones) | presence on seed 13 | assumed | geology, biomes | no | D, undeclared |
| GeoFields seeds 1-24 totals | caves >= 20, limestone > 1.5 x shale | assumed | geology, caves | no | C, good shape |
| WorldTests pinned landforms (Overhangs, HighPeaks, RiverDeltas, RimLip) | landforms | Want, gaps in 2.1 | terrain, erosion, hydrology | no | D |
| WorldTests.SplitFalls Gen(14) | split > 0 on seed 14 | assumed | hydrology | no | D, undeclared |
| WorldTests.WorldsHaveRivers Default | rivers > 10, peak > 300 | assumed | hydrology | no | C on 1 seed |
| WaterQueryTests | liquid kinds present | Want, gap in 2.1 | hydrology, caves | partly | D |
| SlabTests | slabs present, then rules | Want, gap in 2.1 | rock, objects | mesh test yes | B over a D world |
| CreatureTests.SharedPartSpeciesSpawn and loops 1-8/1-32/1-64 | species spawn | 1 of 10 declared | biomes, creatures | no | C/D, undeclared |
| WorldChecks via `TestWorlds.Default` and the CLI sweep | invariants | n/a | all | no | B |

CONFIRMED: about 75 Wants are declared; roughly 20 test groups assert presence
on `TestWorlds.Default`, `Get(3)`, `Gen(14)` or seeds 1-4 with no Want at all.

## 2. Wants weaker than their tests (proposals of 12-19)

Status 12-22: nothing left to tighten. All 13 Wants of 2.1 are gone with their
pins, because their tests moved to small authored worlds; both splits of 2.2
are in. See `test-minis.md`.

### 2.1 Tighten Has (CONFIRMED gap; each helper is extracted from the test so test and Want share one definition)

| Want | Test | Test needs beyond Has | Proposed Has |
|---|---|---|---|
| ShrineAndMarket | TownTests.DistrictsFollowTheLand 188-221 | shrine and market among towns with >= 2 civic members (211) | union of civic roles over towns with civic.Count >= 2 holds both |
| MineTown | TownTests 98-126 | `SiteQuality(mouth 0)` returns Mine, and a resource-poor 500 m site of equal quality exists (108-115) | extract `PoorSite(field, worldM, q)`; Has requires both |
| LavaCave | CaveTests 664-671 | a placed CaveLava light (glow > 0) | append a CaveLava light check |
| CaveDripstone | CaveTests.LargeDripstone 422-447 | T==1 speleothems, both hanging and standing | append both |
| (new) CaveChamber | CaveTests.SeedsGrowEveryClass 106-120 | a "chamber" class cave | new Want, added to the cave Pins list |
| HallPool | CaveTests.ChamberPools 365-390 | >= 2 pools over pins (HallPool and WideCavePool can share one pool) | `CavePools().Length >= 2` plus the hall check |
| Volcano | DiscoveryTests.EruptedRock 476-500 | fresh > 0 and ashOwn > 0 | extract `EruptedGround(w)`; Has requires both |
| RiverDeltas | WorldTests 77-86 | `Deltas[0].Heads[0]` exists | `Deltas[0].Heads.Count > 0` |
| HighPeaks | WorldTests 59-75 | > 100 windward and > 100 lee cells | extract `RainShadow(w)`; Has requires counts, ratio stays in the test |
| Slabs | SlabTests.FallenBlocks 173-191 | fallen > 0 | extract `FallenBlocks(p)` |
| PoolAndBrook | WaterQueryTests 71-86 | a river sample classed River | extract `RiverHits(p, q)` |
| Oasis | DiscoveryTests 862-864 | `OasisPools().Length >= OasisStride` | same |
| EveryKind | ObjectTests 365-385 | > 10000 placed | same count in Has |

### 2.2 Not one Has (needs restructuring)

- FeaturePassSitesStayValid: 28 kinds over fixed seeds. Proposal: one Want per
  kind (most exist) and loop over those pins, so a lost kind names itself.
- SharedPartSpeciesSpawn: 10 species, 1 declared. Proposal: one Want per
  species, or a `SharedSpecies` Want whose Has requires all 10 on one seed.
- HYPOTHESIS: OldLava (PlantsWait divides by erupted cells; needs > 0 and a
  young stand) and CaveLabyrinth (LabyrinthDarkens needs far > 4r) may also
  need tighter Has.

Applying 2.1 moves pins (rescan); it changes no assertion. Every helper is
lifted from the test, not reimplemented.

## 3. Most exposed tests

1. FeaturePassSitesStayValid: 28 undeclared kinds on 5 fixed seeds.
2. SharedPartSpeciesSpawn: 9 undeclared species.
3. WorldTests.SplitFalls on hard seed 14.
4. ObjectTests.SeaStacks arches on Default (coast lanes are active).
5. Towns on Default / Get(3): >= 4 plans, a landmark on seed 3.
6. Discovery 1-4 loops: hot springs InRange(3,4); moving one source changes 3/4 to 2/4.
7. GeoFields on Default: every rock kind on seed 13.
8. ObjectTests.RiverBanks: every bank id on Default.
9. Default NotEmpty for monuments, great mushrooms, burnt camps, watchtowers.
10. Pins-union tests (SeedsGrowEveryClass, ChamberPools, ShrineAndMarket).

CONFIRMED drift examples (git log): 12-19 coast-cliffs "authored-dry-region:
seed 11 no longer shows the scenario" and "pin SunkenTemple stale for
generator 435"; 12-16 "Repin seeds drifted by GV 408"; 12-11 erosion re-pin;
pin refreshes at GV 424, 436, 438, 439; the 12-19 rock change that moved a
shrine, a steep town, stairs and cave columns, and the coast change that
pushed the only 512 lava cave (seed 57 of 64) out of range.

## 4. Failure attribution since 12-10

CONFIRMED from `stabby-checks.csv`: 4198 runs, 1188 failed (28%). 976 failed
runs are ad-hoc `slot.sh` and carry no step, so they cannot be attributed.
Of 212 failed `check.sh` runs: 33 (16%) infra only (runaway 16, timeout 8,
killed 6, hang or lock 3); 82 (39%) tests or sweep only; 80 (38%) tests or
sweep mixed with an infra signal; 17 (8%) other. `fail_class`
(slot-lock.sh:58) knows only infra and world-check, so it cannot separate
drift from defects.

HYPOTHESIS, from commits (68 repin or pin-refresh commits vs about 11 defect
fixes) applied to the 212:

| Cause | Share | Examples |
|---|---|---|
| fixture drift (pins, Default presence) | 45-50% | GV 408/424/435/436/438/439 repins, coast-cliffs scenario loss |
| infrastructure (runaway, OOM, timeout, hang) | 25-33% | 12-15 merge five runaways, 12-18 killed at 14.0 GB, 12-16 erosion-fixes killed |
| real defects | 20-25% | 12-18 daily faults seeds 14, 20-22 (GV 419), 12-16 town slabs, 12-18 rockfall defects (GV 422) |

The split is rough; the point is that drift is the largest single cause and
nothing records it as drift. Section 5 fixes that.

## 5. Report statuses: precondition unmet vs behaviour failed

CONFIRMED: Pin() and SeedOf() already know when a precondition is unmet
(TestSeeds.cs:95, 98, 107, 115) but throw a plain XunitException, so the run
reads as an ordinary failure.

Proposal, least change:
- Add `PreconditionUnmet : XunitException` in TestSeeds; the four throw sites
  use it, with message prefix `PRECONDITION UNMET`. It still fails the test;
  nothing turns into a pass or a skip.
- Tests with undeclared Default presence (section 1) move to Wants over time,
  so their unmet precondition also arrives through Pin().
- check.sh tests.sum counts `PRECONDITION UNMET` lines separately ("3 failed:
  1 behaviour, 2 precondition"); `fail_class` gets a `fixture` class so the
  checks log separates drift from defects.
- pins.sh already rescans stale pins; a run whose only failures are
  precondition-unmet is visibly unresolved until the repin commit lands.
- Repins stay visible as `seed-pins.txt` diffs. pins.sh should log one reason
  per moved pin in pins.log and the commit message: `moved NAME a -> b:
  generator change` vs `NAME lost its feature on a (Has false)`. The scanner
  already knows which case applies; today it prints neither.

## 6. Distribution coverage of the 25 + 5 sweep

CONFIRMED (Program.cs Sweep): the sweep reports check violations, timings,
memory, fallbacks, work tallies and three feature ratios (mines linked, towns
shaped by terrain, lighthouse towns lit). `Metrics()` (land %, lakes, rivers,
deltas, volcanoes, biome %) runs per seed in `gen` only, never aggregated, with
no baseline. daily.sh records only time medians. 30 seeds suffice for
presence rates; nothing records them.

Missing, smallest useful set:
1. Share of seeds with each discovery kind, cave class, cave pool and light
   kind, and creature species, plus median count. Replaces the 1-4 loops and
   Default NotEmpty asserts.
2. Towns per world and resource mix (mine, harbour, craft).
3. Feature edits per shape (butte, cenote, slot canyon, slabs, overhang, rim
   lip, speleothem).
4. Hydrology tails: deltas with heads, split falls, oasis, bog and hot-spring pools.
5. A stored baseline per metric with a tolerance band, so drift is flagged as
   a change rather than breaking a pin.

## 7. Migration plan (priority order, no rewrite)

Status 12-22: steps 3, 5 and 7 are settled by `test-minis.md`. Of step 6, the
daily sweep now names the features its seeds hold and warns of missing ones;
the rates, the medians and the baseline file are still open.

1. Done in this branch: FRAGILE warning for late or sole pins (pins.sh,
   check.sh), measured world memory in WorldBudget, rotating nightly seeds.
   CONFIRMED placed-world footprint, measured vs old estimate: 256 59 vs
   44 MB, 512 143 vs 75 MB, 1024 393 vs 201 MB; the walk takes 20-135 ms
   once per kind and size. HYPOTHESIS: caches filled lazily after the first
   measurement (town plans, cave queries) add more and are not counted.
2. `PreconditionUnmet` and the `fixture` class (section 5). Small, makes
   drift measurable.
3. Tighten the 2.1 Wants with helpers extracted from tests; one repin.
4. Pin pins.sh move reasons into pins.log and repin commits.
5. Convert undeclared Default / fixed-seed presence asserts (section 3 items
   3-9) to Wants, highest exposure first.
6. Add sweep tallies 6.1-6.4 and a baseline file; then move the 1-4 loops,
   CreatureTests loops and Pins aggregates to them and delete those asserts
   only once the tally checks the same rate.
7. Move shape and mesh asserts (Butte, Cenotes, SlotCanyon, slab mesh,
   households) to sandboxes where the scenario is not the point.
