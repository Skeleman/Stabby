# Test world stages (3d5 part 2, 2026-12-17)

Stages follow the pipeline in `Features.Place`:

| Stage | Built by | Holds | Cache entry |
|---|---|---|---|
| ground | `TestWorlds.World`, `TestSeeds.World` | `GeneratedWorld` (generate + settle: terrain, erosion, hydrology, climate, biomes) | `world-s-n` |
| rock | `TestWorlds.Rock`, `TestSeeds.Rock` | + `TerrainDetail`, `Features.Rock`: overhangs, arches, caves, mines, buttes, tors, lips, craters, cenotes, sea stacks, slot canyons, raised slabs, cave sinks | `rock-s-n` |
| placed | `TestWorlds.Default/Place/Get`, `TestSeeds.Pin` | + towns, slab support, object field, boulders, springs, pools, dens, vaults, discoveries, roads, tunnels, dungeon links, cave brooks, pads, trails | `placed-s-n` |

Each entry's key hashes the IL reachable from its stage's roots (`CodeReach`), so a towns change keeps the cached
ground and rock entries. Objects are built per chunk from the placed field and are not a stage. A placed
entry holds only Place's outputs (edits, graphs, sites, roads); it is read on top of the rock entry's world,
detail and rock stage, whose objects it references by their walk order, and a hash of that walk rejects it when
the rock entry differs, so one process loading both stages holds the world once. Place leaves world, detail
and rock stage byte-identical (`PlacedWorldsMatchFresh`).

`CachedWorldsMatchFresh` (merges, ~5 s alone) rebuilds the default world and its rock stage fresh and compares
them with the cache, and round-trips the cached placed outputs onto the fresh rock stage. `PlacedWorldsMatchFresh`
(Category=Daily, `check.sh --full` only, ~15 s alone) also places the fresh world and compares the outputs.

## Moved

| Test | Before | After | Reads |
|---|---|---|---|
| CoatContrastTests (2) | placed | ground | biomes, materials |
| GroundBakeTests.CorruptChunksOrGroundAreRejected | placed | ground | materials |
| WorldTests moraine loop, L208, L315 | placed | ground | W only |
| DiscoveryTests.EruptedRockAtTheSurfaceWearsItsOwnGround, PlantsWaitForEruptedGroundToSettle | placed pins | ground pins | W only |
| TestWorldsTests fingerprint of seed 4 | placed | ground | fingerprint |
| WorldTests.DrySeedsGrowRimLips | placed pin | rock pin | lip edits |
| CarvedMeshTests (5 labyrinth/overhang meshing tests, MazeSeed) | placed | rock | carve edits, graphs |
| CaveFabricTests.PlacedCavesTakeTheirRock | placed | rock | natural edits |
| CaveTests.LabyrinthDarkensAwayFromMouths, TunnelsAreNarrowFineAndVaried | placed | rock | graphs, edits |
| GeoFieldsTests cave rock ratio (24 worlds at 512) | placed | rock | graphs |
| ObjectTests tors, tor bases, buttes, sea stacks | placed | rock | landform edits |
| WorldFileTests.OverhangsSurviveTheFile (two re-places at 512) | placed | rock | overhang edits |

## Stays placed

Anything reading sites, towns, roads, discoveries, the object field, boulders, pads, slab falls, cave
brooks or `WorldChecks.CheckCaves` (cave brook checks need the brook channels added in placed):
CaveTests.SeedsGrowEveryClassAndPass and HallsBuildAtFullSize, cave pool/light/dripstone/ice/lava tests,
Mine, Slab, Road, Town, TownWorks, TollHouse, Stair, Structure, Shed, Inn, Household, People, Foliage,
DungeonLink, PadWork, Density, Weathering, most DiscoveryTests, GroundBake live-stage comparisons,
WorldTests.GameScaleWorldPlacesFeaturesAndPassesChecks, CarvedMeshTests steep borders (boulders) and
edits-per-cell (all kinds).

Pin scans still run on placed worlds. `TestSeeds.Rock/World` check the pinned seed against the want at
their own stage and fall back to `Pin` (which rescans) when it no longer holds.
