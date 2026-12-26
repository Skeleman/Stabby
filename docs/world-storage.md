# Layered world storage

Today every per-cell layer lives on the base grid (`WorldConfig.Size`), so a
finer height grid would multiply the cost of every layer. The goal is height
alone on the finest grid, the other layers at fixed sizes in metres, and water
stored as features. Generation still runs on grids; only the baked file and
the loaded world change. Target: ground height at 8192 (2.8 m cells), reached
through 4096 and 6144.

## Where the bytes go today

- Disk, raw: about 29 B/cell. The chunks hold 6 (height, biome, flags, rest,
  ground) plus the sparse water block. The ground bake holds 23
  (Amp, Offsets, Beach as float32, Relief and PieceStart as 4 B,
  Hard 1; dunes only where they are).
- Memory: about 130 B/cell (estimated from allocations, not profiled). The
  same data is held several times: the managed `GeneratedWorld` after
  `MapSync.Shed` (about 25), managed `DetailArrays` and lake mask (about 27),
  the `GroundData` blob (27), `TerrainLookData` (24), look textures (about 25)
  and the object field index (4). Offsets, lake levels and Beach each exist 3-4
  times.

## Resolution per layer

| Layer | Grid |
|---|---|
| Height | finest, 2048 to 8192 |
| Soil (ground index) | half the height resolution |
| Detail fields (Amp, Hard, Relief, Beach) | 11.25 m |
| Dunes | terrain cell, in 90 m tiles found through the area grid (`Dunes.Pack`); a world without dunes stores nothing |
| Strata offsets, biome+variant zone (u16) | 45 m, blended by `BiomeBorder.Warp` |
| Climate | its 45 m nodes, no longer expanded to every cell |
| Lakes | feature list |
| Rivers | segment graph |
| Sea | height below 0 and no lake |

Water features:

- Lakes: id, level, liquid, mix, outlet, outflow, bounding box and a row-span
  extent. At load the spans become a u16 lake-id grid at 11.25 m, so "under a
  lake, at what height, which lake" is one lookup.
- Rivers: the segments Relink builds today (path, surface, discharge, width,
  depth, falls, shelves, mix, end, downstream). The river piece index moves to
  45 m bins. Discharge at a point comes from the nearest piece.
- Sea: sea level 0; a cell is sea when its height is below it and it is not
  in a lake.
- Drainage receivers are not stored; nothing at runtime needs them once
  segments, outlets and tints are baked.

## Estimated sizes

| Map size | Disk before (raw / compressed) | Disk after (raw / compressed) | Memory before | Memory after |
|---|---|---|---|---|
| 2048 | 147 MB / ~50 MB | 61 MB / ~20 MB | ~545 MB | ~66 MB |
| 4096 | 587 MB / ~205 MB | 90 MB / ~35 MB | 2.2 GB | ~97 MB |
| 6144 | 1.32 GB / ~460 MB | 137 MB / ~55 MB | 4.9 GB | ~150 MB |
| 8192 | 2.35 GB / ~820 MB | 203 MB / ~80-120 MB | 8.7 GB | ~225 MB |

Height stays as 16-bit codes at a 2 cm step: a 64-cell chunk at 8192 is 180 m
across, well inside the 1310 m range a chunk can hold. The predictor changes
from the previous-cell delta to a 2D gradient predictor (W + N - NW), zigzag
coded in byte planes, estimated at 0.8-1.3 B/cell compressed. In memory the
codes stay u16 with a base per chunk, decoded inside the sample function.
Height-only load at 8192 on a 4-core laptop is estimated at 0.4-1 s, once the
per-cell Relink and water tint passes are gone from load.

## Staged plan

1. Drop in-memory duplicates. No format or generator change.
2. Done: water is baked as features and the water surface, discharge, lake
   id, receiver and river planes are gone (12 to 6 B/cell; rest stays, it
   holds sediment grades). `WaterBlock` stores lakes as cell runs, river
   segments, deltas and three sparse `CellMap`s (lake cover, off-river
   surfaces, channel flow ends), sent as one extra checksummed chunk.
   `Hydrology.Lake`, `River`, `Cover`, `Surface`, `Channel` and `FlowEnd`
   answer per cell from 16x16 bins. Load skips Relink and the water tint
   pass. `WaterBlockTests` proves the index equals the generation grids.
3. Done: sea comes from height. The chunk flags no longer carry it; load
   sets `Sea` to height below sea level outside lakes
   (`WorldChunks.SeaFromHeight`), and a core check holds generation to that
   rule. Generated sea sits at -1 m or lower; land below 0 is always lake
   floor.
4. Done (strata offsets and beach still per cell): grid strides in `WorldConfig`: zone grid, climate on nodes, look textures
   at 45 m. GeneratorVersion bump; biome checks and border shots.
5. u16 height in memory plus the 2D predictor. Chunk version bump. Measured 12-23: decoding the stored codes costs a ground sample 6.6% (median) in .NET, so heights stay float until a faster decode exists.
6. Finer height grid: 4096, 6144, then 8192. The sample function gets separate
   height and detail indices. Proof: the fast path still matches the general
   mesher vertex for vertex, sweeps pass, launch stays within a minute.
7. Soil at half the height resolution.

## Risks

- Bake memory at 8192: generation grids at about 100 B/cell come to about
  7 GB. Erosion probably has to run on tiles, or hydrology on a coarser grid.
- Chunk sync: the water block gets one checksum and is resent whole on a
  mismatch. Checksum tiles stay a fixed size in metres.
- Rule 2: lake and river grids are indices rebuilt at load from the features,
  never a second stored copy.
- Seams: each layer is bilinear on its own grid, so the sample stays a pure
  function of position and meshes stay crack-free.
