# Geology contract

Status: diagnosis and design for Zach's review (12-20). No generator change yet.
Lands after b/slope-process (regolith and hillslope transport); the cards below say
which ones wait for it.

## The problem

Mountains read as layer cakes: the same bands repeat up every face, and the bands
drawn on a face are not the bands that shaped it.

## What is true today (seed 3, measured with `stabby geology`)

1. **One repeating sequence.** `content/materials.json` holds one list of 8 strata,
   59 m in all (`MaterialLibrary.PeriodM`, Materials.cs:666). `RockMass.RockAt`
   (RockMass.cs:529) and `RockMass.Bed` (RockMass.cs:501) both read
   `u = (h + offset) / period` and take its fraction, so the sequence repeats forever
   in height. The regional offset (18 m noise, 6 m/km tilt, 40 m fault throws,
   Materials.cs:693) and folds shift the phase; nothing changes the period.
   Seed 3 at 256 (90 m cells): steep faces span a median 6.9 sequence repeats (p90 10.3,
   max 20.2); the highest land, 1207 m, is 20.5 periods. A 0.5 m scan up each face
   column finds a median 5 rock-kind changes (p90 24, max 72).
2. **Rock type and strength read different coordinates.** True, and worse than the
   audit says. `RockAt` reads world height plus `Offset(i)` = `off + expose`, where
   `expose` is 4% of a 1.2 km blur of (fold - uplift) (RockMass.cs:368, 511).
   Strength (`Massive` -> `Lithology`, RockMass.cs:564, 583) reads rock coordinates:
   `h - lift * rate * Years + fold + off`. The two differ by the full uplift (often
   hundreds of metres), so their phase in the 59 m cycle is unrelated.
   Seed 3: of steep cells in plain strata (1.6% of steep cells; the rest sit in
   bodies), the drawn stratum differs from the strength stratum on 92% and the rock
   kind on 87%. Phase gap median 16 m of the 59 m cycle, near random; drawn versus
   used hardness differs by a median 0.3 (p90 0.6) on a 0-1 scale.
   Three more strata coordinates exist:
   - `RockMass.Layer` (RockMass.cs:414) for partings: `h + 0.5 * off + 70 m noise + expose`.
   - `NearField` ledges (NearField.cs:964, 1103) read `h + Offset` plus their own
     1.5 m and 0.15 m warps and pick partings from `MaterialLibrary.Sedimentary`,
     which uses a fourth period, 40 m (`RockTypePeriodM`, Materials.cs:538).
   - The terrain shader (`TmStrataWarp`, TerrainMaterials.hlsl:386, used at 405)
     adds fold (up to +-67 m), swell (0.18 x height, so +-180 m at 1000 m), dip,
     pinch and three band noises, then derives hardness from the strata texture alpha
     (hlsl:414). So the drawn band, the shaded ledge, the partings and the strength
     all sit at different heights.
   This breaks rule 2 (one representation per fact).
3. **Hardness is the only mechanical property.** True. One number per point
   (`Hardness`, `Bulk`) drives erodibility (`Erodible = 1 - hard`, RockMass.cs:605),
   standing slope (`Hold`, `SlopeFactor`, 607-613), block standing and wave cut in
   `BlockFailure`, regolith production (`Regolith.Produce` on b/slope-process reads
   `Erodible(Bulk)`), and feature siting (`Landforms`, `Overhangs`, `Mines`,
   `Cliffs`). Joints add only a random per-block hardness nudge
   (`JointContrast` 0.18, RockMass.cs:562; `Blocks.Hard`), and block spacing is one
   constant for the whole world (`Blocks.SpacingM` = 100 m, Blocks.cs:18). Library
   materials have `jointM` and `bedM`, but only the old rock slabs (since removed) read them, after erosion.
4. **Two uplift fields.** True. `Sketch.BuildUplift` (Sketch.cs:777) samples the
   plates, then cuts corridors (837), lakes (840), tapers the coast (841-842) and
   raises plateau highlands (max). Erosion uses that field (`s.Uplift`,
   Erosion.cs:33, 372). `RockMass` samples the plates again on its own
   (RockMass.cs:348-359) and uses the raw value for the rock coordinate and plutons.
   Seed 3, as rock-coordinate shift over the 10 My run: the two agree on most land
   (median 0) but differ by over 4.7 km on the worst 10% of land cells (max 10.9 km,
   sketch lower than plates by 2.2 km or more on 10%): corridors, lakes and coast
   taper. There the buried rock is from the wrong depth entirely.

## Target

Rock is one 3D field in rock coordinates. A point's rock coordinate is
`z = h - U(i) + S(i)`: height, minus the uplift that point has received (the one
uplift field erosion uses), plus one structure displacement (fold, thrust steps,
regional tilt and faults), stored once per cell. Below that sits a finite column of
formations chosen per region. A kilometre face cuts each formation once, so it shows
a few distinct units, not 17 repeats. Cross-cutting bodies (plutons, dikes, lava)
replace the column where they are present.

## Formations (authored data)

A new `content/geology.json`, read by `Stabby.Content` into a `GeologyLibrary`.
The 8-stratum list and the offset, tilt and fault numbers move there from
`materials.json`. Each formation:

| Field | Range | Meaning |
|---|---|---|
| `thicknessM` | 20-1500 | mean thickness; varies along the formation from its own stream |
| `members` | 0-12 | beds inside it: rock (library material), share, thickness spread 0-1, continuity 0-1 (chance a member is present at a place), optional `cycles` 1-6 |
| `layering` | 0-1 | how visible bed boundaries are, drawn and shaped; 0 = massive |
| `fractureSpacingM` | 3-150 | mean joint spacing |
| `fractureStrikeDeg`, `fractureSpread` | 0-180, 0-1 | main joint direction (relative to the structure's strike) and its scatter |
| `weathering` | 0.2-3 | regolith production multiplier, separate from strength |
| `strength` | 0-1 | today's hardness: incision, standing slope, wave cut |
| `weathersTo` | ground material id | grain of its regolith (granite to grit, shale to flaky scree) |
| `permeability` | 0-1 | stored, unused until karst (see below) |

There is no cohesion field (see Cohesion).

**Columns.** A column is an ordered list of formations over a basement (massive
granite or gneiss). Province kinds from the plates (belt core, belt flank, rift,
hotspot track, stable interior) each list candidate columns; each province draws
one from `Rng.Stream(seed, "geology-column")`, and formation thickness varies by a
low-frequency field from `"geology-thickness"`. Members pinch out by continuity from
`"geology-members"`. Repetition survives only where a formation authors `cycles`
(a cyclothem or flysch), never as a global period.

**Different landscapes from different inputs to the same systems:**

| Landscape | Inputs | What makes it |
|---|---|---|
| Granite domes | basement exposed in belt cores; layering 0, fracture 40-100 m, low weathering, high strength | big blocks fail rarely and whole; regolith stays thin; erosion leaves rounded bare domes and slabs |
| Jagged limestone | thick limestone, layering 0.3, fracture 4-10 m near-vertical, low weathering, high strength | small blocks fall often along joints; columns, pinnacles, narrow gullies |
| Rounded uplands | mudstone or deeply weathered granite, high weathering, moderate strength | regolith outpaces removal; creep rounds every crest |
| Banded sedimentary country | many thin members, high contrast, layering 0.9, fracture tied to bed thickness | soft members retreat under hard ones; ledges, benches, stepped canyon walls |

No landscape has a generator of its own.

## Property order and what each changes alone

1. **Fracture spacing and direction.** Sets the shape of what breaks off. Wide spacing
   gives domes, slabs and clean walls; close vertical joints give columns and narrow
   gullies; close bedding (thin members, high layering) gives ledges and blocky
   scree. It also sets boulder size and where gullies start.
   - Read by: `Blocks` (site spacing and direction per point instead of the fixed
     100 m and noise-only turn), so `BlockFailure` fails blocks of that size with no
     edit of its own; fall volumes and held boulders follow block size. `RockRelief`
     reads spacing instead of library `jointM`. The fine-channel work (slope-process
     plans D-E, mid-scale erosion row) reads spacing and direction as where flow
     concentrates: a channel starts more easily on a joint line, and joint direction
     steers first-order gullies.
   - Hardness keeps: incision rate, standing slope, wave cut, siting scores.
   - Visible alone: block-fall volumes by formation. On seed 3 a 60 m-spaced granite
     column and a 6 m-spaced limestone column should differ in median fall volume by
     more than 10x, and the limestone faces show gullies at joint spacing.
2. **Weathering rate.** Decides bare rock versus soil cover, separately from how fast
   rivers cut it.
   - Read by: `Regolith.Produce` (b/slope-process plan A), the one consumer. It reads
     `RockMass.Erodible(rock.Bulk(i, h - d))` today; it reads the sample's
     `Weathering` instead, and nothing else changes.
   - Hardness keeps: river incision, block standing, wave cut, and everything listed
     under 1.
   - Visible alone: bare-rock share by formation. A strong, slow-weathering granite and a
     weak-ish fast-weathering mudstone of similar strength should differ in median
     regolith depth on 25-40% slopes by more than 3x; the mudstone uplands read
     rounded and grassed, the granite bare.
3. **Cohesion: no new number.** Rock that stands is already `Hold(strength)`.
   Loose material stands at its ground material's stable angle: the library's
   `ground.repose` per material, which the regolith plan's critical slope
   (`ReposeSlope`, 0.72 today, one value) should read per grain once a formation
   names what it `weathersTo`. That covers cohesion.
4. **Permeability: deferred.** Later it would split rain into runoff and infiltration:
   permeable rock (limestone, sandstone, basalt) feeds fewer, larger channels and
   springs where it sits on an impermeable member; soluble permeable rock grows karst
   (cenotes, sinks, caves) by process instead of placement. It is stored now and read
   by nothing until a karst card.

## One sample function

`Geology.At(i, z, ref GeoSample s)` in `Stabby.World`, engine-free, fills:
formation, member, rock kind, strength, weathering, fracture spacing and direction,
distance to the bed boundary above and below, layering, and surface material id.
It replaces `RockAt`, `MassRock`, `KindAt`, `Hardness`, `Bulk`, `Bed`, `Lithology`,
`Parted` and `Partings`. Callers: erosion, block failure, regolith, coast cut,
`Cliffs`, `Landforms`, `Overhangs`, `RockRelief`, `CaveRock`, `Mines`, `GeoFields`,
`Detail` (bake), `NearField` (ledges from bed boundaries) and `WorldChecks`.

The shader reads the same answer: per cell the column id and the rock-coordinate
offset `S - U`, plus one small column atlas texture (row per column, depth along
x: colour, layering, strength for relief). The level is `wp.y + offset`, as now;
`TmStrataWarp` goes (card 1). A small organic wobble on boundaries stays as
surface detail, bounded by the bed fade (2.5 m), so drawn and shaped boundaries
agree within it.

Neither the offset nor the column id is saved with the world. Both are derived
on load from the stored terrain and the seed (rule 16: generation-only data is
never saved, prefer deriving on load). Today the offset is derived in
`TerrainLook` and `Detail` and cached float32 in the ground bake for fast start
(16 MiB at 2048, unchanged since before this design); the column id is a
province lookup and is not stored at all. Card 1 widened the GPU biome texture
from RG16F to RG32F because a half float loses metres at offsets near -10 km
(+16 MiB GPU at 2048, scales with cell count, streams with the terrain).

## Deleted when this lands

- materials.json: `strata`, `offsetAmplitudeM`, `offsetWavelengthM`, `tiltPerKm`,
  `fault*`, `blockDipPerKm` (moved to geology.json as structure and columns).
- `MaterialLibrary`: `PeriodM`, `Bands`, `Offsets`, `RockTypePeriodM`, `Sedimentary`,
  `Strata`, `StrataAroundRocks`.
- `RockMass`: `Bed`, `Bands`, `band`, `bandRock`, `cycles`, `CycleVary`, `Lithology`,
  `expose`, `SheetDipShare`, `ExposeBlurM`, `Offset`, `BandOffsets`, `Layer`, `warp`,
  `Parted`, `StrataParted`, `KindParted`, the private plates sample; the `Sheets` and
  `Basin` body kinds with `Beds`, `trait`, `tilt` (their job moves into formations).
  Intrusion and dike bodies stay as cross-cutting bodies.
- `Partings` (the whole class).
- `Blocks.SpacingM`, `Blocks.Hard`, `RockMass.JointContrast`.
- `NearField.Ledge` warps (`LedgeWarpM`, `LedgeRagM`) and its `Sedimentary` read.
- Shader: `TmStrataWarp`; the `sed` term from `_StabbyRockC.y`; hardness from strata
  alpha (`lerp(0.82, st.a, sed)` plus band noise); `_StabbyStrataPeriod`.
- Editor: `GameCapture.Sedimentary`.
- CLAUDE.md rule 2, "rock strata by world height plus a regional offset", becomes
  "rock from the one geology sample in rock coordinates" (needs Zach, rule 9).

## Cost

- Bake: the structure field reuses today's arrays (offset, fold, uplift), so no new
  full-grid pass. A sample is a column lookup (binary search over at most about 30
  members) plus the cross-cutting body loop it already runs; today's `Massive` runs
  `Bed`, `Lithology`, the body loop and partings noise. Expect erosion time within
  +-1 s of the 24-27 s at 2048. Varying block spacing raises the block count in
  close-jointed regions: a 6 m spacing over a whole province would be about 280x
  the 100 m count there, so `Blocks` keeps a floor at the grid cell (11 m at
  2048) and finer joints act only through `RockRelief` and channel starts.
  Estimate +2-5 s at 2048; the 60 s budget holds.
- Memory: the column id is derived per province on load, so no per-cell field;
  the offset is derived on load and cached in the ground bake as before. Atlas:
  under 64 KB. Saved-world delta at 2048 for the whole design: 0 bytes.
- Per frame: removes 7 noise evaluations (`TmStrataWarp`) and the band noises used
  for hardness; adds one atlas fetch and one column-id fetch (the id can share
  the existing `_StabbyRockMass` texture's spare channel). Net cheaper; card 6
  benches it under `slot.sh --alone=gpu`.

## Footprint against rule 16

| Card | Saved world (2048) | Memory | Why it fits |
|---|---|---|---|
| 1 | 0 | GPU +16 MiB (biome texture RG16F to RG32F) | precision fix on a derived field; no new fact |
| 2 | 0 | 16 KB, any size | `Sketch.Structure`: 64x64 float, a 1.5 km blur of the sketch uplift; derived from the sketch on load, never saved |
| 3 | 0 (geology.json is content, under 4 KB) | under 64 KB managed | authored data, not a field |
| 4 | 0 | per-formation numbers only | fracture comes from formation data, sampled on demand |
| 5 | 0 | 0 beyond slope-process's regolith field | weathering rate is formation data |
| 6 | 0 | atlas under 64 KB GPU; province map at regional resolution if it must be cached | column id derived per province, stored coarse if at all |
| 7 | 0, possibly negative | fewer body records | sheets and basins fold into formations |

Any card that finds it must store a per-cell field reports its size on disk and
in memory at 2048 and how it scales, as rule 16 asks.

## Cards

Each card bumps GeneratorVersion unless it says identical output.

| # | Card | Check in WorldChecks | Seed impact | Waits for slope-process |
|---|---|---|---|---|
| 1 | **One rock coordinate** (done, GV 452). `RockAt`, NearField ledges and the shader offset read the strength coordinate (`h - lift * rate * Years + fold + off`); deleted `expose`, the sheet warp, `Sedimentary`, `RockTypePeriodM`, `TmStrataWarp`; banding visibility is the formation's `layering`. Strength is unchanged. | `CheckRockAgrees`: drawn rock kind equals strength rock kind on steep faces (seed 3 at 512: 206 of 287 differed before, 0 after) | every seed, look only; seed 3 shots | no |
| 2 | **One uplift.** RockMass reads `Sketch.Structure`, a coarse 1.5 km blur of the terrain's uplift field, instead of re-sampling plates; the blur keeps bed dips coherent (no fault-like jumps between cells) | `CheckRockAgrees` plus the geology report (bed dip, repeats); the structure is the only uplift RockMass holds | every seed, terrain changes (strength coordinate moves) | yes (re-pins every erosion number) |
| 3 | **Geology data and sample.** `geology.json` with one column that reproduces today's sequence (8 members, `cycles` unbounded), `GeologyLibrary`, `Geology.At`; RockMass delegates | none new; fingerprints identical | none | no |
| 4 | **Fracture spacing and direction** (property 1) | `CheckBlocksFollowRock`: median fall volume per formation tracks its spacing | every seed, terrain | yes (Blocks feeds BlockFailure) |
| 5 | **Weathering rate** (property 2) | `CheckWeatheringCover`: regolith depth on mid slopes orders by formation weathering | every seed, terrain and ground | yes (Regolith only exists there) |
| 6a | **Finite column, no world period** (done, with card 2). The repeating 59 m sequence becomes one authored column of seven formations (7.2 km, 108 beds), clamped at both ends; repetition comes only from a formation's `cycles`; layering is per formation in the shader pattern texture and NearField ledges; variant slope is read relative to its biome, like height | `CheckFaceRepeats` | every seed, terrain, look and pins | no (landed with card 2) |
| 6 | **Regional columns.** Province columns (several columns, one per province), thickness and member fields, no global period; shader column atlas and id | `CheckFaceRepeats`: on faces over 300 m relief, a member appears no more often than its formation's authored `cycles` | every seed, terrain and look; multi-seed | yes |
| 7 | **Retire sheets, basins, partings.** Sheet and basin bodies become formations in columns; NearField ledges read bed boundaries | existing cliff and ledge checks | every seed | after 6 |

Cards 1 and 3 can merge now, in either order. 2, 4, 5 and 6 merge after
b/slope-process plan A; 4 and 5 are independent of each other. 7 follows 6.

## Open questions for Zach

1. Rule 2 says strata follow world height plus a regional offset. The strength path
   already uses rock coordinates (rock rises with uplift and erosion cuts down into
   it). Change the rule text so colour follows strength? Recommend yes: it is the
   only way the drawn band is the band that shaped the face.
2. Card 1 changes the look before columns exist: bands will tilt and fold with the
   ranges (hundreds of metres across a belt) instead of lying level. Merge it alone,
   with shots? Recommend yes; it fixes the mismatch now and shows the structure.
3. Column granularity: one column per province kind with stream variation, or per
   drawn sketch region? Recommend per province kind, a handful of columns each,
   so variety is data and the sketch stays a sketch.
4. Should any repetition stay? Recommend only authored `cycles` (at most 6) inside
   specific formations, such as flysch or coal-measure cyclothems.
5. Close jointing below the grid cell (under 11 m at 2048): act only through
   `RockRelief` and channel starts, or add a finer erosion stage?
   Recommend the former until the mid-scale erosion row decides on finer steps.
