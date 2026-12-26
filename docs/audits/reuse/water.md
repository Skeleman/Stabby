# Reuse audit 5: water and liquids

Read-only audit at origin/main. Every claim was checked by reading the code unless marked "unverified". Line numbers marked `~` are approximate.

## Summary

- One liquid table, one sheet mesh builder and one surface shader already serve lakes, rivers, fall curtains, cave brooks, pools, springs and the sea. This is the strongest shared system in the area.
- The swell is the main defect: the CPU and GPU versions are two hand-written copies that no longer compute the same surface, and nothing tests them against each other.
- Fall mist, steam and geyser columns sit outside the shared lighting, fog and cave-darkness path.
- Several small formulas and constants are typed by hand on both the C# and the shader side.
- There is no CPU query for the drawn water surface. This must exist before swimming, boats or floating objects are added.

| Class | Count |
|---|---|
| Already correctly shared | 9 |
| Legitimately specialised | 5 |
| Duplicated implementation that should be consolidated | 5 |
| Fragile cross-system coupling | 6 |
| Missing shared methodology that should be established before adding more content | 2 |

## (a) Liquid kinds: definition and rendering map

Common to every row unless noted: definition is `LiquidDef` (`src/Stabby.World/Materials.cs:268-282`, validated 556-597) loaded from `content/materials.json` "liquids", uploaded as `_StabbyLiquid` (`unity/Assets/Viewer/TerrainLook.cs:138`) and read by `Liquid(id,row)` / `Mixed(i,row)` (`unity/Assets/Viewer/Shaders/Water.shader:15`, `~344`). Mesh builder is `unity/Assets/Viewer/WaterGeometry.cs`. Shader is `Water.shader`. Lighting is main light + `CaveSky` + `LocalLightsGlint` + `StabbyMixFog` + `StabbyDeckMix` (`Water.shader:417`, `912`).

| Kind | Liquid id source | Mesh builder | Shader path | LOD path | Streaming | Surface query |
|---|---|---|---|---|---|---|
| Lake | lake's liquid + `WaterMix` tint | `Lakes` 210-265, `SheetBuffers` 290-400, kind alpha 0.5 | `Sheet`, swell scaled by `SwellOf` (280-286) | CPU coarse/fine grid by `Detail.ScreenSize` (`unity/Assets/Game/LakeSwell.cs`), shader gate `SwellPxLo/Hi` | per chunk (`Terrain.cs:~1560-1571`) | `Hydrology.WaterSurface`, `Lake.Level` |
| River | `RiverLine.Liquid` + `Mix` | `River` 821-934, `RiverBuffers.Row` | `Sheet` river branch, no swell | none on the sheet (unverified beyond mesh density) | whole world in one pack (`Terrain.cs:1574`) | `RiverLine.S` |
| Waterfall curtain | river's liquid | `FallAt` 78-119, `RiverBuffers.Curtain` | `Curtain` 352-423, blended with `Sheet` in `frag` (`~927`) | shader constants `CurtainPxLo/Hi`, `LipPx` (`Water.shader:78`) | with the river | none |
| Fall spray and mist | river's liquid, row 9 colour, `SprayAmount` | `MistBuffers.Foot` 622-700 | `FallMist.shader` kinds 0, 1 | content pixels `_StabbyMistPx` (`content/objects.json:639`, `Terrain.cs:1482`) | with the river | none |
| Cave brook | fixed `"water"` (`WaterGeometry.cs:961`), default tint | `CaveBrooks` 956-987, reuses `Row` and `Current` | `Sheet` river branch | as river | whole world (`Terrain.cs:1576`) | `CaveBrook.Points` |
| Cave fall | fixed `"water"` | `CaveFall` 989-1015, reuses `Curtain` with no detail and no mist | `Curtain` | as curtain | with brooks | none |
| Spring, mud pot, geyser, bog, quicksand, oasis, cave, cenote, volcano pool | `LiquidPool.Liquid` (`src/Stabby.World/Pools.cs:7-17`) | `Springs` 705-753, `Pool` 755-789, kind alpha 0 | `Sheet` pool branch (`PoolFeather`, `PoolShore`), no swell | none | per object field (`Terrain.cs:2147`) | `LiquidPool.Level`, `Wet[]` |
| Steam vent, geyser column, fumarole | none (untinted, `FallMist.shader:209`) | `MistBuffers.Vent`, `Column` | `FallMist.shader` kinds 3, 4 | `_StabbyMistPx.zw`, `_StabbyColumnPx` | per object field | none |
| Sea and coast | liquid 0, kind alpha 1 (no sea entry in the table) | `Sea` 1017-1045, camera-snapped graded grid | `Sheet` with `SeaChop`, full swell, crest foam | grid growth `SeaGrowth`, shader gate | one mesh | sea level + `world.Sea[]` |
| River mouth | river's liquid fading to zero tint | `River` 918-931 (`MouthFade`, `MouthFlare`), `OverSea` 936-952 | `Sheet` | as river | with the river | none |

No brine liquid exists at this commit. Collision or swim queries do not exist for any kind; creatures only avoid wet cells (`unity/Assets/Game/CreatureData.cs:122-149`).

## (b) Swell parity: CPU `WaterSwell` against GPU `Swell`

CPU: `src/Stabby.World/WaterSwell.cs` (constants 19-41, `Sample` 79-119, `Wave` 121-130). GPU: `Water.shader` (constants 73-92, `SwWave` 108-115, shore helpers 117-119, `Swell` 121-162, vertex use `~555-571`).

| Term | CPU | GPU | Match |
|---|---|---|---|
| Train count | 7 | `SwTrains = 7` | yes |
| Train wavelengths | `TrainLength` | `SwTrainL` | yes, typed twice |
| Train directions | `TrainX`/`TrainZ`: (0.8,0.6) (0.96,-0.28) (0.53,0.848) (0.99,0.141) (0.6,0.8) (0.894,0.447) (0.707,0.707) | `SwTrainD`: (0.799,0.602) (0.156,0.988) (0.966,0.259) (0.515,0.857) (0.999,0.052) (0.669,0.743) (0.899,0.438) | no, trains 2 to 7 differ |
| Waves per train | one | two crossing waves (heading and its perpendicular, second at +0.41 phase), weighted by alignment with the shore way | no |
| Amplitude share, sharpness, phase | `TrainPart`, `TrainSharp`, `TrainPhase` | `SwTrainP`, `SwTrainS`, `SwTrainPh` | yes, typed twice |
| Frequency and rate | computed from length and gravity | `SwTrainInvL`, `SwTrainRate` typed in as precomputed numbers | values agree today, hand-derived |
| Wave shape | `Wave` | `SwWave` | yes |
| Group envelope | depth 0.3, heading (0.8,0.6), length 260, speed 4 | same numbers, but depth is scaled and flipped by the shore way (`ShoreWay`, 164-168) | constants yes, behaviour no |
| Phase warp | `WarpGain`, `WarpA`, `WarpB` | same | yes, typed twice |
| Peak normaliser | `OpenPeak` computed from the tables | `SwPeak = 3.3 * 1.3` written by hand | agrees today, hand-derived |
| Shore band | start 12, full 4, ref 8, breaking 0.39, ease 0.125, fade 0.3, peak share 0.5 | same numbers on line 90 | yes, typed twice |
| Shore sharpening depth | `SharpDepth = 6` | `SwSharp = 2.5` | no |
| Shore distance | depth / real bed slope, floor `MinSlope = 0.03` | depth / fixed `SwShoreSlope = 0.05` | no |
| Gravity | `Gravity = 9.81` | `SwG = 9.81` | yes, typed twice |
| Time base | caller's `t` | `StabbyTime`, slowed by viscosity (`1 - 0.7 * visc`) | GPU adds a per-liquid term |
| Per-kind parameters | `WaterSwell.Sea`, `WaterSwell.Lake` | same values uploaded as `_StabbySwellSea`, `_StabbySwellLake` (`TerrainLook.cs:139-140`) | yes, one source |
| Amplitude scaling | none | times lake-size weight (`SwellOf`), times `1 - visc`, times screen-size gate, per-train screen-size gate | GPU only |
| Kinds that swell | caller decides | kind alpha > 0.25 only: lakes and sea; pools, springs, rivers never | GPU only |

Verdict. The two do not match as height functions. They share the wave shape, the per-kind parameters and most table values, but differ in six of the seven train headings, in the crossing-wave structure, in the shore sharpening depth, in the shore distance model and in every GPU-only scale factor.

Drift. Every shader table is a hand-typed literal, including derived numbers. No file is generated and no test compares the two. `tests/Stabby.World.Tests/WaterSwellTests.cs` tests the CPU function only; its one shader-reading test (`FineSwellThresholdSitsBelowShaderGate`, 203) pins `SwellPxLo` and nothing else.

Visible symptom. None today, because `WaterSwell.Sample` has no runtime caller: the only runtime use of the class is `WaterSwell.PeakAmplitude` for lake LOD (`unity/Assets/Game/Terrain.cs:1532`). The first feature that samples the CPU swell (swimmer height, boat bob, floating debris, shore wetness) will sit out of phase with the drawn surface and at a different height, by up to the full swell amplitude (about 0.4 m on lakes, more on the sea).

## (c) Other CPU/GPU water maths written twice

| Formula | CPU | GPU | State |
|---|---|---|---|
| Fall discharge response `saturate(log2(1 + q) / 9)` | `WaterGeometry.cs:636` | `Water.shader:357`, `529`, `964` | four hand copies; mist amount and curtain look drift if one changes |
| Fall time `sqrt(2 y / 9.81)` | `Hydrology.FallThrow` (`src/Stabby.World/Hydrology.cs:382`) | `Water.shader:358`, `982`; literal 9.81 also at `445`, `526` | gravity typed in at least seven places across three files |
| River slope encoding `SlopeRange = 0.1` | `WaterGeometry.cs:43` (encode, 837) | `Water.shader:~76` (decode) | hand mirror, no test |
| Kind encoding in vertex alpha | `WaterGeometry.cs:60` (1, 0.5, 0) | thresholds `0.99`, `0.25`, `* 2` in `Water.shader` (`~556`, `Sheet`) | hand mirror, no test |
| Swell screen-size gate | `TerrainViewDef.SwellFadePixels` (content `terrain`), CPU fine switch must sit at or below it (validated) | `_StabbySwellPx` uploaded by `Terrain.Allowed`, with curtain and lip windows in `_StabbyCurtainPx` | one source in content (card 4) |
| Flow direction and current | `Current` (`WaterGeometry.cs:408-409`), baked into vertex colour and tint | read only | one source, no duplication |
| Shore foam and shore fade | none | `Sheet` only, from `_StabbyBed` and `_StabbySlope` | one source, GPU only |
| Fall mist placement and size | `MistBuffers.Foot` (C# constants 40-58) | motion and density only (`FallMist.shader:22` constants) | split by role, not duplicated |
| Geyser cycle | `Structures.GeyserCycle` (`src/Stabby.World/HotSpring.cs:52`) baked per vertex | `FallMist.shader:62` evaluates it on `_StabbyClock` | one source |

## Findings

### Already correctly shared

1. One liquid definition. `LiquidDef` (`Materials.cs:268-282`) from `content/materials.json` reaches every sheet, curtain and spray through `_StabbyLiquid` (`TerrainLook.cs:138`, `Water.shader:15`, `FallMist.shader:19`).
2. One sheet builder and one surface shader for lakes, rivers, brooks, pools and sea (`WaterGeometry.cs:290-400`, `Water.shader` `Sheet` `~589-925`). Depth absorption, foam, refraction, film, glow and opacity are all table-driven, so a new liquid entry reaches every kind.
3. The fall curtain is part of the river mesh and the same shader. Lip and foot are a per-vertex blend (`curt.x`, `Water.shader:~927`) rather than two meshes meeting, and `Curtain` uses the same liquid rows, `CaveSky`, local lights and fog as `Sheet` (`352-423`).
4. Spray colour and amount come from the liquid: row 9 (`FallMist.shader:209`, also used by `Curtain`) and `SprayAmount` (`WaterGeometry.cs:824`).
5. Water tint is one system: `WaterMix` (`src/Stabby.World/WaterTint.cs:6-20`) carries biome tint along rivers, into lakes (`LakeInflow` 22, `Inflows` 33-51); delta handling unverified.
6. One clock: `StabbyTime` for all water motion and `_StabbyClock` for geyser cycles, with the cycle itself defined once (`HotSpring.cs:52`).
7. One pool type. `LiquidPool` (`Pools.cs:7-17`) serves spring, mud, bog, quicksand, oasis, cave, cenote and volcano pools, and one `Pool` mesh routine draws them (`WaterGeometry.cs:755-789`).
8. Lake mesh LOD uses the shared screen-size policy (`Detail.ScreenSize`, `Detail.Holds` in `LakeSwell.cs`).
9. Cave brooks and cave falls reuse the river row, current and curtain routines (`WaterGeometry.cs:956-1015`) instead of a second builder.

### Legitimately specialised

10. Sea mesh: a camera-snapped graded grid (`WaterGeometry.cs:1017-1045`, shader `SeaSnap`). An unbounded surface needs a different mesh from a bounded lake; it still uses the same shader and liquid rows.
11. Fall and mist geometry tuning lives as C# constants (`WaterGeometry.cs:40-58`). These describe mesh shape, not liquid look, so they need not be in the liquid table.
12. `FallMist.shader` as a separate billboard shader. Soft particles and puff motion are a different problem from a refracting sheet. Its lighting is covered by finding 26.
13. Three streaming paths: lakes per chunk, rivers, brooks and sea as whole-world packs (`Terrain.cs:1574-1582`), pools and steam per object field (`Terrain.cs:2147`). Each follows the data it is built from. Whether river parts are culled per reach is unverified.
14. Road bridges test cells for standing water (`src/Stabby.World/RoadBridges.cs:136`, `163`) rather than reading a surface height. Deck clearance above the river surface is unverified.

### Duplicated implementation that should be consolidated

15. Swell constant tables are typed by hand on both sides, including derived values (`WaterSwell.cs:19-41`, `Water.shader:80-90`). See section (b).
16. Fall discharge response is written four times (`WaterGeometry.cs:636`, `Water.shader:357`, `529`, `964`).
17. Gravity and the fall-time formula are literals in `WaterSwell.cs:19`, `Hydrology.cs:382` and `Water.shader:90`, `358`, `445`, `526`, `982`.
18. Shader helpers are copied between the two water shaders: `Grad`, `Noise` and the `Turn` matrix (`Water.shader:17-39`, `FallMist.shader:21-45`) and `ScreenPx` (`Water.shader:~350`, `FallMist.shader:47`). The `_StabbyLiquid` declaration is also repeated instead of included.
19. Plunge-pool radius has three sources: `Hydrology` for authored falls (`Hydrology.cs:385`, `450`, `495-514`), `WaterGeometry.PoolRadiusOf` for falls inferred from a surface drop (`WaterGeometry.cs:115-125`), and `CaveBrook.PoolR` (`WaterGeometry.cs:999`). Terrain carving reads only the first (`src/Stabby.World/NearField.cs:213`, `283-286`), so an inferred fall draws froth sized by a radius that no basin was carved for (symptom unverified).

### Fragile cross-system coupling

20. The swell function itself has diverged between CPU and GPU (section (b)). Latent until a CPU caller exists.
21. `SlopeRange` is mirrored by hand (`WaterGeometry.cs:43`, `Water.shader:~76`). A change on one side silently rescales rapids, white water and plunge.
22. Liquid kind is encoded in vertex alpha (`WaterGeometry.cs:60`) and decoded with bare thresholds in the shader. Adding a kind means finding every comparison by hand.
23. The swell gate is mirrored by hand but pinned by a test (`FoliageDefs.cs:40`, `WaterSwellTests.cs:203`). This is the working precedent for the cards below.
24. Screen-size LOD thresholds for liquids live in three places: CPU policy (`Detail`), content pixels for mist and steam (`content/objects.json:639`), and shader-local constants for curtain, lip and swell (`Water.shader:78`, `~92`). The curtain cannot be tuned with the mist it stands in.
25. Cave falls inherit the curtain but not the rest of the fall: no mist, no terrain hugging, liquid fixed to water, discharge invented from width times a constant depth (`WaterGeometry.cs:961`, `989-1015`). The missing mist is probably a consequence of finding 26.

### Missing shared methodology that should be established before adding more content

26. No shared liquid lighting include. `FallMist.shader` lights with `_StabbySky * 0.9 + 0.12` plus the main light and fogs with URP `MixFog` (`FallMist.shader:190-211`). It has no `CaveSky`, no local lights and no `StabbyMixFog` or `StabbyDeckMix`, all of which the sheet and curtain use. Expected symptom: spray, steam and geyser columns stay lit in caves and on dark nights and fog differently from the water they rise from (visual effect unverified, code path verified). Every new airborne liquid effect will repeat this.
27. No CPU query for the drawn water surface. Height sources are scattered (`Hydrology.WaterSurface`, `Lake.Level`, `RiverLine.S`, `LiquidPool.Level`, sea level, `CaveBrook.Points`), the mesh lifts are private constants (`RiverLift`, `LakeLift`, `WaterGeometry.cs:41`), and the swell cannot be reproduced on the CPU. Swimming, boats, floating objects and deck clearance all need one `surface height and liquid at (x, z, t)` call.

## Inheritance and integration completeness

"World check" means a routine in `src/Stabby.World/WorldChecks.cs` that runs on generated worlds. Captures are editor shots judged by eye and are not counted as tests.

| System | Implements itself | Shared systems consumed | Policies it must obey | Neighbours it transitions into | Integration tested |
|---|---|---|---|---|---|
| River mesh | centre-line rows, bend, plunge, mouth flare | `LiquidDef`, `WaterMix`, `Current`, `Sheet` shader | liquid look: yes. Lighting, fog, cave: yes. Screen-size LOD: none found | lake (tint via `LakeInflow`; mesh join unverified, lifts differ: 0.1 against 0.5), sea (`MouthFade`, `OverSea`), banks (bed depth fade) | `CheckLakeJoins` 763, `CheckRiverMouths` 654, `CheckLakeOutlets` 683, `CheckRiverBed` 338. World side only; no test of the drawn mesh join |
| Waterfall curtain | parabolic rows, terrain hugging, lip runs, foot bend | river liquid and tint, `Hydrology.LipRuns`, `FallThrow`, `Curtain` shader | liquid look, lighting, fog, cave: yes. LOD: own shader constants (finding 24) | river above (shared vertices, blend weight), plunge pool below (froth by pool radius), terrain behind | `CheckFalls` 472, `WorldTests.SplitFallsKeepOrderedLipRunsInsideTheirSheet`, `FallPoolsReachTheLipAboveAndEndWithTheirStep`. Open-seam count exists only in a capture (`GameCapture.Waterfall.cs:34`, `55`) |
| Fall spray and mist | puff placement, counts, motion, density | liquid row 9, `SprayAmount`, discharge | liquid colour: yes. Screen-size LOD: yes, from content. Lighting, fog, cave darkness, local lights: no (finding 26) | curtain foot, pool surface, air | none |
| Cave brook | channel trace, banks, sinks (`src/Stabby.World/CaveBrooks.cs`) | `RiverBuffers.Row`, `Current`, `Sheet` shader | lighting and cave darkness: yes through `CaveSky`. Liquid: fixed water, no tint | cave pool, sink, spring leaving the mouth (join with a surface river unverified) | `CheckCaveBrooks` 1817, `CheckCaveBrookBanks` 1720, `CaveTests.StreamsRunDownhillToSpringsPoolsOrSinks`, `SpringRunningBackIntoItsMouthFails` |
| Cave fall | shaft and plunge placement | `RiverBuffers.Curtain`, `Curtain` shader | liquid look and cave darkness: yes. Mist: none. Hugging: none | brook above, shaft pool below | `CheckCaveFalls` 1878, `CaveTests.CaveFallsDropIntoTheirShaftPools` |
| Springs and hot, mud, bog, quicksand, oasis pools | pool siting and flood fill (`Pools.cs`, `HotSpring.cs`) | `LiquidPool`, `Pool` mesh, `Sheet` pool branch | liquid look, lighting, fog: yes. Swell: off by kind. LOD: none | ground rim (`PoolFeather`, `PoolShore`), steam above | `CheckPools` (`DiscoveryChecks.cs:61`), `DiscoveryTests.HotSpringsSitInHotspots`, `BogPoolsSitShallowInWetland`, `OasesHoldWaterAmongPalms` |
| Geysers, steam vents, fumaroles | cycle timing, column and vent puffs | `GeyserCycle`, `_StabbyClock`, `MistBuffers` | Screen-size LOD: yes, from content. Liquid colour: none (untinted). Lighting, fog, cave: no (finding 26) | pool below | `DiscoveryTests.GeyserCyclesDifferPerSite`, `GeysersAndMudPotsSitOnSteadyGround`. Nothing on the steam itself |
| Cenotes and cave, volcano pools | shaft or crater siting (`Cenotes.cs`, `CavePools.cs`, `VolcanoPools.cs`) | `LiquidPool`, `Pool` mesh, `Sheet` | liquid look (water or lava), cave darkness: yes | cave floor, shaft walls, cave brook inflow | `CheckCenotes` 1440, `CheckCavePools` 2165, `CheckVolcanoPools` (`VolcanoChecks.cs:81`), `CaveTests.ChamberPoolsSitInTheirCarveAndHallsHoldTheLargest` |
| Lake swell | coarse/fine grid choice, lake-size weight | `Detail.ScreenSize`, `WaterSwell.PeakAmplitude`, shader `Swell` | Screen-size LOD: yes. Liquid: lakeSwell row, viscosity | shore (shore wave, fixed slope), river inflow and outlet (swell meets a non-swelling river sheet; join unverified) | `WaterSwellTests` (CPU only), `PeakAmplitudeBoundsLakeLift`. No CPU/GPU parity test |
| Sea and coast | snapped grid, chop, crest foam | `Sheet`, liquid 0, `_StabbySwellSea` | liquid look, lighting, fog: yes | beach (shore wave and swash), river mouth (tint fade), coast cliffs and coast falls (no separate coast-fall code found; treated as ordinary falls, unverified) | `CheckRiverMouths` 654, `CheckDeltas` 207, `WorldTests.SomeLargeRiversSplitIntoDeltas` |
| Bridges over water | placement (`RoadBridges.cs`) | wet-cell lookups | none of the liquid policies apply | river surface below (clearance unverified) | none found for clearance |

Seams that have no automated test: river sheet into lake sheet, swell at a river inlet or outlet, curtain mesh seams, mist against curtain and pool, brook leaving a cave mouth into a surface river.

## Proposed cards

1. Generated swell constants and a parity test (S).
   - Shared: one constants source in `WaterSwell.cs`; a generated HLSL include holds the tables and derived values (`InvL`, `Rate`, peak, gravity) that `Water.shader` now types by hand.
   - Reach: lake and sea swell, the shore wave and the swash that calls `SwWave`.
   - Guard: a test regenerates the include and fails on any difference, in the manner of `FineSwellThresholdSitsBelowShaderGate`.
   - Stays specialised: the GPU crossing-wave structure, screen-size gates and viscosity terms. This card records them; it does not remove them.

2. One liquid shader include (S).
   - Shared: `Grad`, `Noise`, `Turn`, `ScreenPx`, the `_StabbyLiquid` declaration and accessors, the kind thresholds, `SlopeRange`, the discharge response and the fall-time function, used by `Water.shader` (forward and shadow passes) and `FallMist.shader`. The C# side takes `SlopeRange`, kind values, discharge response and gravity from the same generated constants as card 1.
   - Reach: sheet, curtain, curtain shadow, spray, mist, steam, columns.
   - Guard: lint that fails when either shader declares these names locally or contains a bare `9.81`.
   - Stays specialised: each shader's own motion and density code.

3. Mist and steam on the shared lighting path (M).
   - Shared: a lighting function for airborne liquid taking `CaveSky`, local lights, `StabbyMixFog` and `StabbyDeckMix`, as the curtain does.
   - Reach: fall spray, fall mist, steam vents, geyser columns, fumaroles; then enable mist on cave falls.
   - Guard: lint that every shader reading `_StabbyLiquid` includes the cave and fog headers; one capture pair (cave fall, night geyser) for the look.
   - Stays specialised: soft-particle density and billboard placement.

4. Liquid LOD thresholds in one place (S).
   - Shared: curtain, lip and swell pixel thresholds move beside the mist and steam thresholds in the terrain view definition and upload with them.
   - Reach: curtain, lip, swell, mist, steam, columns.
   - Guard: validation that mist fades no later than the curtain it belongs to; the existing swell gate test then reads content instead of parsing the shader.
   - Stays specialised: the lake coarse/fine mesh switch, which is CPU geometry.

5. One CPU water surface query (M).
   - Shared: `surface height, liquid id, depth and flow at (x, z, t)` in the world library, wrapping lake level, river line, pool level, brook rows and sea level, with the mesh lifts as named public constants. Decide here whether the CPU swell is brought to match the GPU or the GPU is simplified; either way the result is pinned by a sampled parity test built on card 1.
   - Reach: lake, river, pool, cave brook, sea. Proof: a test samples each kind in a generated world.
   - Guard: the parity test plus a check that the mesh builder reads the same lift constants.
   - Stays specialised: per-kind storage of the level data.

6. One plunge-pool rule (S).
   - Shared: pool radius and centre from one function in `Hydrology`, used for authored falls, inferred falls and cave falls.
   - Reach: surface falls, inferred drops, cave falls. Proof: `CheckFalls` and `CheckCaveFalls` compare the drawn radius with the carved one.
   - Guard: those two checks.
   - Stays specialised: cave shaft carving, which shapes rock rather than sizing a pool.

Not proposed: merging `FallMist.shader` into `Water.shader`, chunking river meshes, or adding a sea liquid entry. The problems differ or the gain is unproven.
