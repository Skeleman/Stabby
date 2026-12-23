# World data footprint

Audit of every world data structure from generation to GPU, seed 3, measured at 512 and 2048 and projected to 8192.
The aim: a local feature must not cost memory or time across the whole world.

## How to measure

`stabby footprint --seed 3 --sizes 512,2048 [--top 40] [--out file]`

- Three stages, each walked by reflection (reference-identity, first path owns an object):
  - gen: the GeneratedWorld right after Generate.
  - bake: the same path as `stabby bake`, walking the world, the TerrainDetail arrays and the GroundBake.
  - load: WorldFile.Read, then TerrainDetail, then Shed. This is what a client or server keeps.
- Per array it prints bytes, occupancy, wasted bytes, deflate size (load stage only), growth per 4x side and a projected 8192 size.
  - Occupancy is the share of elements that are neither all-zero nor equal to element 0.
  - Wasted bytes = bytes x (1 - occupancy).
- It also prints disk bytes per ground section, edit payload counts, stage times, and peak working set.
- Heap totals are process-wide and include earlier stages. Use the walked totals instead.
- Cost: about 2 min and a 3.6 GB peak at 2048. Run it under `slot.sh`.
- Unity-side sizes are derived from texture formats and dimensions in code, not captured.

## Scaling

The map area is fixed: a cell is 45 m at 512, 11.25 m at 2048 and 2.8 m at 8192. So:

- O(cells): N² arrays grow x16 per 4x side. At 8192 every float N² field is 256 MiB.
- O(features): edits, objects and placed packs grow about x1 to x2.
- O(perimeter): rock blocks and river pieces grow about x4.
- Superlinear: the river piece cell index (`Detail.arrays.Items`) grows x26 per 4x side, because every piece is listed in every cell it touches.

## Totals at 2048 (512 in brackets)

- Disk: world file 54.1 MB (25.7 MB). Projected 8192: about 500 MB.
  - ground section 1 (offsets, beach, hard, bare, rock blocks, wall): 20.1 MB packed
  - placed objects: 20.9 MB, stored uncompressed and already dense, O(objects)
  - height/rest/ground chunks and water: 3.7 MB
  - amp: 3.4 MB
  - edits, caves, roads and towns: 3.5 MB
  - rivers, dunes and relief: 2.5 MB
- Managed memory after load (CLI): 205 MB walked (about 13 MB at 512). Projected 8192: about 3.2 GB.
- Unity native, GroundData blob: 16-24 bytes per cell, so 64-96 MB at 2048 and 1-1.5 GiB at 8192. It replaces the managed Detail arrays after `TerrainDetail.Release`, so it is not an extra copy at rest, only during load.
- Unity GPU, N² textures, about 160 MB at 2048:
  - Forest RGBA32 with mips: 21 MB
  - Tones: 16 MB
  - WaterLevel RGFloat: 32 MB
  - Biomes RG16: 16 MB
  - `_StabbyPlume` RGBA8: 16 MB
  - Slopes and Bed RTs: about 21 MB each. They are capped at 2048 by FieldRes, so they stay flat at 8192.
- Generation peak: working set 1.9 GB, heap 472 MB.
- Bake peak: working set 3.6 GB.
- Load: 352 ms in the CLI.

## Inventory, ranked by waste plus duplicates

Sizes are in MB on seed 3. The 4096 column is measured by the CLI except where marked calc. (Unity-side sizes from formats). Waste = size x (1 - occupancy), plus any extra copies.

| # | Structure | Owner, where it lives | Life | Occ. | 512 | 2048 | 4096 | 8192 proj. | Waste 2048 | Why dense |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | Beach (float N²) | TerrainLookData, WaterLevel.G (no longer saved since fp-coast) | CPU and GPU | 24% | 1 | 16 x2 copies | 64 x2 (calc.) | 256 x2 | 44 | grid lookup; it is just `Smoothstep(seaCells)` |
| 2 | Offsets, strata (float N²) | GroundData.Offset, TerrainLookData.Offsets, Biomes RT G | saved, CPU x2 and GPU | 100% | 1 | 16 x3 | 64 x3 (1 measured) | 256 x3 | 32 (copies) | real everywhere; largest packed disk item (17.5 MB) |
| 3 | Forest weights (RGBA8 N²) | TerrainLook static byte[], FarShade NativeArray, GPU texture | runtime | - | 1 | 16+16+21 | 64+64+85 (calc.) | 256+256+340 | 32 (copies) | the CPU copies stay after upload |
| 4 | Lake level (CellMap of level bits) | `Detail.LakeLevels`, GroundData.LakeStart/LakeLocal/LakeLevel | built at load | 99% | 0.02 | 0.26 | 1.4 | 4.8 | 0 | sparse since fp-lake (was a 16 MB float N² at 1%) |
| 5 | `_StabbyPlume` (RGBA8 N² RT) | TerrainLook.Field / WaterQuery.Plume | runtime GPU | <1% | 1 | 16 | 64 (calc.) | 256 | 16 | world-UV sample; only river-mouth boxes matter |
| 6 | seaCells, coast distance (float N²) | GeneratedWorld, filled by `Shed()` | runtime | 25% | 1 | 16 | 64 | 256 | 12.3 + duplicate of #1 | its only play-time reader is `WaterQuery.Grows` near the sea |
| 7 | Relief (uint N²) | Detail.arrays, GroundData | saved | 23% | 1 | 16 | 64 | 256 | 12.6 | grid lookup |
| 8 | Amp (float N²) | Detail.arrays, GroundData | saved | 24% | 1 | 16 | 64 | 256 | 12.5 | grid lookup |
| 9 | River piece index (ranked CellMap of river cells, Items int) | Detail.arrays, GroundData PieceSlot/Bits/Base/End/Items | saved | 100% | 0.3 | 0.4 + 6.8 | 1.4 + 43 | about 5 + 280 | 0, but Items grows x6 from 2048 to 4096 | per-cell candidate list |
| 10 | RockBlocks (byte, kinds x tone blocks) | Detail.arrays | saved | 9.3% | 0.3 | 5 | 5 | 20 | 4.6 | coarse grid, O(perimeter) |
| 11 | Bare, Rest (byte N²) | Detail.arrays, GeneratedWorld | saved | 13% | 0.25 each | 4 each | 16 each | 64 each | 3.6 each | grid lookup |
| 12 | FeatureEdit slab/fall payload, 104 B of 192 B | Ground.Edits, GroundData.Edits | saved | 68% of edits use it (46% at 512) | 4.9 | 6.5 | 4.3 (all records) | about 13 | 2.1 | one struct for every shape |
| 13 | Dunes (ushort N²) | Detail.arrays | saved | 0 on seed 3; dense N² once any dune exists | 0 | 0 or 8 | 0 or 32 (calc.) | 0 or 128 | up to 8 | per-cell pack |
| 14 | Ground, Sea (byte/bool N²) | GeneratedWorld | saved | 25% | 0.25 | 4 each | 16 each | 64 each | 3.1 each | grid lookup; small |
| 15 | Height, Hard (N²) | GeneratedWorld/GroundData, Detail | saved | 100% | 1 / 0.25 | 16 / 4 | 64 / 16 | 256 / 64 | 0 | real everywhere; keep dense |

### Generation and bake only (freed before play)

| Structure | 2048 | 8192 proj. | Notes |
|---|---|---|---|
| RockMass (`W.Rock.*`, 13 fields) | 215 MB | 3.4 GB | fully used; dropped by WorldFile.Read |
| Sketch grids (Plateau, Cliff, Beach, Valley, ValleyRun, Coast, Uplift, Land, Landmark) | 120 MB | 1.9 GB | 1-26% occupied; **rebuilt on the client** (see below) |
| Water grids (LakeCover 0%, LakeId 1%, DischargeM3s, WaterSurface, Receiver, IsRiver) | 84 MB | 1.3 GB | dropped by `ShedGrids` |
| GeoFields (Fertility, SoilM, toWater, Rock) | 52 MB | 0.8 GB | bake only |
| SlabPieces cache | 8.7 MB | O(features) | bake only |

## Findings on the suspects

- **Lake level**: confirmed. A 16 MB dense float at 1% occupancy, built at load from data that is already sparse.
- **`_StabbyPlume`**: confirmed. 16 MB at 2048 and 256 MB at 8192, for a handful of mouth boxes.
- **Dunes**: not seen on seed 3, which has no desert dunes. Any world with one dune pays a full ushort N² (8 MB at 2048).
- **Beach and sea distance**: confirmed. The same fact is held four times (seaCells, Beach on disk and CPU, TerrainLookData beach, WaterLevel.G). `BeachGrid` recomputes the exact CoastDistance that `Shed` already computed.
- **Strata offsets**: dense and real, but held three times.
- **Object exclusion**: confirmed, and missed by the first audit. `ObjectField` kept a private index with one start per world cell and every box padded by the largest object kind: 47 MB at 2048 and 187 MB at 4096. It now queries the shared 64 m `EditGrid` and one 64 m `RiverGrid` with the asking object's own radius (table below).
- **Slab/fall payload on every edit**: mostly refuted. 68% of edits at 2048 are slabs or falls and use it. The waste is 2.1 MB.
- **Held twice**: Beach, Offsets, Forest and Height (blob, Bed RT, FarShade tops) are held more than once. Biome is held as a NodeGrid plus an RT, which is small.
- **River pieces**: starts are now stored for river cells only, 24 to 7.5 MB at 2048 and 112 to 47 MB at 4096. The per-cell item lists stay, since 64 m bins cost 17-20% more per river sample. They are the remaining scaling risk.

### Object placement index, seed 3 (MB = 10^6 bytes)

| Map side | Before | After |
|---|---|---|
| 512 | 3.4 MB | 1.6 MB |
| 2048 | 46.7 MB | 1.8 MB |
| 4096 | 187.4 MB | 1.9 MB |

- Growth per 4x side, 512 to 2048: x13.8 before, x1.1 after. Two 360x360 start tables are 1.0 MB of it at every size.
- At 256 the fixed bins cost more: 0.6 to 1.4 MB.

## Proposals (mergeable cards, best ratio first)

Each card is benchmarked with `stabby footprint --sizes 2048` before and after (structure row and load ms). Cards that touch Unity also need one `perf` run for frame time and load-to-playable.

1. **One coast distance** (World and Viewer)
   - Change: keep `seaCells` and derive Beach from it at its consumers. Drop Beach from GroundBake section 1, from TerrainLookData and from WaterLevel.G, sampling the shared value instead.
   - Saving: 32-48 MB RAM and VRAM at 2048 (512-768 MB at 8192), and 0.35 MB disk.
   - Load: nothing extra, because Shed already computes it.
   - Risk: one smoothstep per sample.
   - Status (fp-coast): Beach left GroundBake (format 32) and BeachGrid reads seaCells. At 2048, section 1 is 16.8 MB smaller raw and 0.21 MB packed. TerrainLookData Beach (16 MB native) and WaterLevel.G stay, derived at load; dropping the blob copy needs Burst to read seaCells directly.
2. **Sparse lake level** (World Detail, GroundData)
   - Change: replace the dense LakeMask/LakeLevel with per-lake levels plus the existing `LakeCells` CellMap, or fixed 32-cell tiles that are null when no lake is present.
   - Saving: 16 MB at 2048, 256 MB at 8192. Load also gets faster (no N² fill).
   - Risk: one bin lookup per near-field sample. Benchmark NearField sampling ns before and after, and keep the dense form if it is more than 2x slower.
   - Status (fp-lake): done. One CellMap holds cover and lake cells with their level, read by `NearField.LakeLevel` in both World and Unity. At 2048 the lake level is 0.26 MB instead of 16 MB in managed and in blob memory. A lookup costs 6.6 ns instead of 0.45 ns (15 ns inside lakes), but a whole `NearField.Sample` stays at 0.66-0.80 us against 0.66-0.67 us, within run noise, so sparse stays.
3. **Plume as a mouth atlas** (shader-lane card)
   - Change: a small texture per river mouth (or a 1/8-resolution RT) plus a mouth list.
   - Saving: about 15.7 MB VRAM at 2048 and 250 MB at 8192.
   - Risk: a shader change, so it needs the shader owner.
4. **Fixed-metre river piece index** (done for object placement; near-field sampling uses sparse starts instead)
   - Change: bin pieces in fixed 45 m cells instead of per world cell. This uses one spatial index for edits and pieces.
   - Saving: 22 MB at 2048 and about 440 MB at 8192, and it removes the x26 growth.
   - Risk: more candidates per query, filtered by bounding box. Benchmark the per-sample query cost.
5. **Shared sparse tiles for low-occupancy N² fields** (Relief, Amp, Bare, Rest, RockBlocks, Dunes)
   - Change: one `SparseTiles<T>` (32x32 cells, a null tile means default).
   - Saving: about 45 MB RAM at 2048 and about 700 MB at 8192. Disk barely changes, since deflate already strips the zeros.
   - Keep Height, Hard and Offsets dense: they are 100% occupied.
   - Risk: one tile indirection per sample. Benchmark NearField build and Ground sampling.
6. **Release Unity CPU copies after upload** (Viewer)
   - Change: drop the static Forest byte[] once FarShade owns the NativeArray, and have TerrainLookData read Offsets from GroundData.
   - Saving: about 32 MB at 2048 and 512 MB at 8192.
   - Risk: low, but a reload or warp must rebuild from the world rather than keep a stale copy.
7. **Store sketch lists, stop the client sketch rebuild** (World, WorldFile)
   - Change: save Ranges, Landmasses, Shores, Highlands, Caves and the landmark list (a few KB) in the file, and drop `SketchInBackground(true)`.
   - Saving: a transient 120 MB at 2048 (1.9 GB at 8192), plus the sketch CPU time at load.
   - Risk: a file format bump, but no generator change.
8. **Compact FeatureEdit payload** (World, GroundData)
   - Change: move the 13-ulong slab/fall payload to a side table indexed from the edit.
   - Saving: 2.1 MB at 2048. Low priority.
9. **Offsets on disk as half** (WorldFile)
   - Saving: about 8 MB of the 17.5 MB packed.
   - Risk: it changes stored values by under 1 mm. It needs Zach's call, because it alters the look within rounding.
10. **Bounded residency for N² textures at 8192** (later)
    - Change: clipmap or streaming of Forest, Tones, WaterLevel and Biomes.
    - Only when 8192 becomes a target: about 1.2 GB VRAM at 8192 against about 75 MB at 2048.

## Against rule 16

| Structure | Verdict | Clause |
|---|---|---|
| Height, Hard, Offsets (one copy) | ok | dense, about 100% real |
| Beach / seaCells / WaterLevel.G | breach | one copy |
| Offsets, 2nd and 3rd copies | breach | one copy |
| Forest, CPU copies | breach | one copy, bounded residency |
| Lake level | ok since fp-lake | sparse |
| `_StabbyPlume` | breach | dense at under 1%, unbounded GPU |
| Relief, Amp, Bare, Rest, RockBlocks | breach until a speed number is given | dense at 9-24% |
| Dunes | breach | a local feature pays world-wide |
| River piece index | starts ok; items keep a measured speed reason | per-cell lists, superlinear |
| FeatureEdit slab/fall payload | breach in letter, small in bytes | optional payload |
| Sea, Ground masks | ok | categorical; every cell holds an answer |
| Climate, Biome, Variant node grids | ok | regional facts stored coarse (45 m) |
| Forest, Tones, WaterLevel, Biomes, Slopes, Bed GPU textures | breach at 8192, minor at 2048 | bounded residency |
| Client sketch rebuild, strata/beach/blocks/wall fallbacks | breach | generation-only rebuilt in play |

### Where the wording misfits what was measured

**Too loose:**
- "Most cells hold real data" has no number. Use non-default occupancy of at least 50% at 2048, as `stabby footprint` reports it.
- "Real data" needs a definition: the value differs from what the sampler returns without the field. Categorical masks (Sea, Ground) count every cell.
- "Jumps" has no number. Use more than 10% per structure, or any new O(cells) array.
- "Regional facts are stored coarse" has no test. Suggest: a field whose values change over less than 1% of adjacent cell pairs is regional.
- "How it scales" should be the growth per 4x side that the footprint command prints. That catches superlinear cases like river Items (x26).

**Too strict:**
- "Each fact has one copy" should allow a transient copy at the load boundary. Rule 10 requires the managed-to-blob conversion, so the managed arrays exist alongside the blob until `Release`.
- Bounded residency and chunk streaming for every GPU field costs real work for about 100 MB at 2048. Suggest requiring it only when a world-resolution texture passes a set share of the GPU budget at the target size (8192: any N² texture).
- "Optional payload, never a field every record carries": at 68% use, the payload wastes 2.1 MB. Suggest that the clause applies when under half the records use the data.

## Enforcing rule 16 (proposal)

**Per-change report:** a change that adds a world field, or widens a shared record, blob or texture, puts one line in its commit taken from `stabby footprint --sizes 2048`. Unity textures and blobs are computed as format x dimensions. The line gives:
- disk bytes, packed
- runtime CPU bytes, managed and native
- GPU bytes
- occupancy
- growth per 4x side
- for a dense field under 50% occupancy: the lookup or render number that justifies it

**Single source:** a fact held in two forms (CPU/CPU or CPU/GPU) names the single source and why the copy cannot be released.

**Daily footprint count (rule 15):**
- The daily run executes `stabby footprint --sizes 512`, about 1 min.
- It logs one counter per structure and stage, plus the disk-section bytes.
- It warns when any structure or the load total grows by more than 10%, or when a new O(cells) array under 50% occupancy appears.
- Unity native and GPU bytes need a small counter that sums format x dimensions at texture and blob creation. This lives in TerrainLook and MapSync, compiled out of play builds.
- Fix the cause; never raise the threshold.

**Generation-only check:** see the next section.

## Generation-only data in play

**Guarantee, two parts:**
- **Test:** after WorldFile.Read, then TerrainDetail, then Release and Shed, the footprint walker must find:
  - no RockMass, GeoFields, sketch grid, SlabPieces or hydrology grid
  - no N² array outside an allow-list (Height, Sea, Rest, Ground, Biome/Variant node grids, seaCells, the stored Detail arrays)
- **Ownership:** make the generation-only builders `internal` to Stabby.World, with InternalsVisibleTo for the CLI and tests only. Runtime code then cannot call them. Builders: `RockMass.Of`, `GeoFields.RockBlocks`, `WorldSketch.Generate`, `WorldSketch.CoastDistance`, `WallDetail.Field`, `WaterQuery.BeachGrid`.
- Today a missing stored array silently falls back to a full generation-time rebuild. After the change it fails with an error, and the fix is to re-bake.

**Current offenders (all at load, none per frame):**
- `GeneratedWorld.SketchInBackground(true)`, called from the client map sync and map file load: a full `WorldSketch.Generate` on the client, about 120 MB transient at 2048.
- TerrainLook strata: `RockMass.Of(w).BandOffsets` runs when offsets are not passed in (215 MB at 2048 if it fires).
- TerrainLook: `WaterQuery.BeachGrid` now reads the cached seaCells, so it no longer repeats CoastDistance.
- TerrainLook.RockTones: `GeoFields.RockBlocks` when stored blocks are missing.
- TerrainLook: `WallDetail.Field` when the stored wall field is missing.
- `Shed()`: computes seaCells (CoastDistance) and the WeatherGrid at load. Both are kept for play.
  - Weather is small (64 KB).
  - seaCells is a 16 MB duplicate of Beach (proposal 1).
- Fast-travel debug (Warp) loops over Biome and Sea at warp time. This is acceptable as an excused warp hitch.
