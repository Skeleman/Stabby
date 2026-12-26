# World data footprint

Audit of every world data structure from generation to GPU, seed 3, measured at 512 and 2048 and projected to 8192.
The aim: a local feature must not cost memory or time across the whole world.

## How to measure

`stabby footprint --seed 3 --sizes 2048,4096 [--top 40] [--out file]`: every row at each size, then both sizes side by side with the growth per 4x side.

- Three stages, each walked by reflection (reference-identity, first path owns an object):
  - gen: the GeneratedWorld right after Generate.
  - bake: the same path as `stabby bake`, walking the world, the TerrainDetail arrays and the GroundBake.
  - load: WorldFile.Read, then TerrainDetail, then Shed. This is what a client or server keeps.
- Per array it prints bytes, occupancy, wasted bytes, deflate size (load stage only), growth per 4x side and a projected 8192 size.
  - Occupancy is the share of elements that are neither all-zero nor equal to element 0.
  - Wasted bytes = bytes x (1 - occupancy).
- It also prints disk bytes per ground section, edit payload counts, stage times, and peak working set.
- Heap totals are process-wide and include earlier stages. Use the walked totals instead.
- Cost: about 2 min and a 4.3 GB peak at 2048, 13 min and a 7.6 GB peak for 2048 with 4096. Run it under `slot.sh`, 4096 only with 10 GB free.

What Unity holds: `tools/scripts/footprint-unity.sh [--seed 3] [--sizes 2048,4096] [--top 40] [--table-only]`.

- It opens one batch editor per size (GameCapture mode `footprint`), holds the camera still, waits 10 s after everything around it has loaded, then walks our statics, systems and views.
- Rows go to `out/footprint-unity-SEED-SIZE.tsv` in the format of the daily footprint history. Kinds: total, counter, objects, gpu, native, managed, beyond.
  - beyond: what Unity reports for a mesh or texture above our size for it.
- On demand, not in the daily: the daily opens no editor. About 5 min for both sizes, plus the 4096 bake when it is missing. It needs 10 GB free.
- The code is in the editor assembly, so no play build holds it.

## Scaling

The map area is fixed: a cell is 45 m at 512, 11.25 m at 2048 and 2.8 m at 8192. So:

- O(cells): N² arrays grow x16 per 4x side. At 8192 every float N² field is 256 MiB.
- O(features): edits, objects and placed packs grow about x1 to x2.
- O(perimeter): rock blocks and river pieces grow about x4.
- Superlinear: the river piece cell index (`Detail.arrays.Items`) grows x41 per 4x side from 2048 to 4096, because every piece is listed in every cell it touches.

### Compact fields, seed 3

Kept after load, managed MB: 153.6 -> 128.8. Coast distance is stored only for land within 180 m of the sea (0.4, was 16.0); Sea is a bit per cell (0.5, was 4.0); Rest and Ground are SparseBytes tiles (1.15 each, was 4.0). Load 0.21 -> 0.14 s. Height stays float: the stored 16-bit codes decode bit-identically but cost a ground sample +6.6% median, +10% p99 and a near mesh +3.8% median, over the 3% / 5% limits. In play heights are already held once on the CPU (the ground blob; `TerrainDetail.Release` drops the managed copy).

Kept after load, MB = 10^6 bytes, from `stabby footprint`. 4096 is projected from the 512 -> 2048 growth per 2x side.

| Row | 512 | 2048 | Growth x4 side | 4096 (projected) | Dense 2048 |
|---|---|---|---|---|---|
| Shore | 0.04 | 0.41 | x10 | 1.3 | 16.8 |
| Sea | 0.03 | 0.52 | x16 | 2.1 | 4.2 |
| Rest | 0.30 | 1.20 | x4.0 | 2.4 | 4.2 |
| Ground | 0.30 | 1.20 | x4.1 | 2.4 | 4.2 |
| **Kept, all** | 40.3 | 131.9 | x3.3 | | |

- At 512 Rest and Ground tiles are 1.15x their dense 0.26 MB: the tile table dominates a small map. They pay off from 1024 up.

### Measured at 2048 and 4096

Seed 3, generator 484, MB = 10^6 bytes. Growth is per 4x map side, so x16 follows the cells and x1 the features. Held is the occupancy at 4096.

| Row | 2048 | 4096 | Growth | Held |
|---|---|---|---|---|
| **Kept in play, all** | 159.2 | 527.2 | x11.0 | |
| seaCells (now shore cells, see below) | 16.8 | 67.1 | x16 | 25% |
| Height | 16.8 | 67.1 | x16 | 100% |
| Relief | 16.8 | 67.1 | x16 | 25% |
| Offsets | 16.8 | 67.1 | x16 | 100% |
| Amp | 16.8 | 67.1 | x16 | 24% |
| River piece lists (Items) | 7.1 | 45.4 | x40.8 | 100% |
| Placed objects | 20.3 | 19.9 | x1.0 | 99% |
| Ground, Rest, Sea, Bare (each) | 4.2 | 16.8 | x16 | 21-25% |
| Hard | 4.2 | 16.8 | x16 | 99% |
| Edits | 8.4 | 8.4 | x1.0 | 100% |
| River pieces | 3.0 | 5.6 | x3.5 | 100% |
| Rock blocks | 5.2 | 5.2 | x1.0 | 12% |
| **World file** | 51.1 | 126.6 | x6.1 | |
| Offsets, hard, bare, rock blocks, wall (packed) | 18.2 | 67.8 | x13.8 | |
| Placed objects | 20.3 | 19.9 | x1.0 | |
| Height, rest, ground, water, header | 4.6 | 16.1 | x12.1 | |
| Amp (packed) | 3.4 | 13.3 | x15.4 | |
| Rivers, dunes, relief (packed) | 2.4 | 7.1 | x9.1 | |

- Rock blocks, wall and the climate, biome and variant nodes stop growing by 2048. Below that they still follow the cells, so the daily's small sizes show them at x16.
- River Items grow faster than the cells. At 4096 they are the sixth biggest row, and all of it is real data.
- Generation holds 460 and 1824 MB, the bake 541 and 2035 MB. Working set peaks: 4.3 and 7.6 GB.
- Load takes 0.36 s at 2048 and 1.2 s at 4096 in the CLI.

## What Unity holds, measured

Seed 3, generator 485, D3D11, 2026-12-23, spawn view, server and one client in one editor. MB = 10^6 bytes. Growth is from 2048 to 4096, so x4 follows the cells.

| Total | 2048 | 4096 | 2048 over empty editor | 4096 over empty editor |
|---|---|---|---|---|
| Managed heap | 886 | 1067 | 149 | 422 |
| Native | 2568 | 3430 | 2132 | 2992 |
| Graphics driver | 1655 | 2048 | 1626 | 2018 |

- Our listed GPU rows sum to 1625 and 2016 MB, which matches the driver total.
- Listed managed rows sum to 211 and 396 MB. The heap over the empty editor moved between 144 and 226 MB in four 2048 runs, so trust the rows, not that total.
- Listed native rows sum to 792 and 1366 MB. A further 768 and 1005 MB is a second copy that Unity reports for meshes and textures we already made GPU-only.
  - Only the editor does this. A small test project with 250 MB of GPU-only meshes held 256 MB of extra native memory in the editor and 1 MB in a player.
  - So the editor totals cannot show a saving from dropping a readable copy. A player can: the same meshes left readable held 257 MB extra there.
- About 570 and 620 MB of native memory has no owner found.

### Biggest rows

| # | Row | Kind | 2048 | 4096 | Growth | Comes from | Copy? |
|---|---|---|---|---|---|---|---|
| 1 | Object meshes | GPU | 389 | 389 | x1 | object definitions, built in code | no |
| 2 | Spare terrain meshes (`pool`) | GPU | 350 | 346 | x1 | nothing, empty until used | no. Measured before [the pool change](#spare-terrain-meshes) |
| 3 | Drawn terrain meshes | GPU | 249 | 248 | x1 | Height, Offsets, edits | derived |
| 4 | Impostor atlases (2) | GPU | 179 | 179 | x1 | object meshes | derived |
| 5 | Ground ids, 180 m tiles with mips | GPU | 2.2 | 7.7 | x3.4 | biome zones, Height slope, Sea mask | derived. Counted, seed 3 |
| 6 | Strata offsets texture | GPU | 17 | 67 | x4 | Offsets | copy. Exact floats: 16 bits over the 8.1 km span would move bands by up to 6 cm |

Next, at 17 and 67 each: Height, Amp, Offset, Relief and Beach (native) and seaCells (managed). River piece lists are 7 and 45. Fixed: unpacked objects 47 beside their packed form 20.

Removed since the first measurement, at 2048 and 4096:

| What | Kind | 2048 | 4096 |
|---|---|---|---|
| Readable copy of object and creature meshes | native, player only | 397 | 397 |
| Two four-byte forest copies, now one two-byte field | managed and native | 25 | 101 |
| `roadStart`, one int per cell, now in the shared 64 m index | managed | 16 | 67 |
| `benchBins`, 16 m bins built on demand, now in the shared index | managed | 17 | not built in that run |
| WaterLevel texture (lake or river level, beach), now 180 m tiles, 3.4 and about 13: open sea and dry inland tiles hold one number. Computed from the tiles held on seed 3 at 2048; 4096 is an estimate from the same shore tiles | GPU, and as much managed during load | 30 | 122 |
| Biomes texture, two floats a cell; now one byte for the palette slot (4 and 17) beside the strata offsets. Computed | GPU, and as much native during load | 13 | 50 |
| Ground colours (`TerrainLookData.Colors`), one slot per cell for one value per 45 m node; 3.1 at both sizes now | native, and as much managed during load | 47 | 198 |
| Plume texture, now 180 m tiles; 0.5% of tiles vary. Counted, seed 3 | GPU, and as much native during load | 16.6 | 66.7 |
| Beach (`TerrainLookData`), now 180 m tiles; 4.0% vary. Counted, seed 3 | native, and as much managed during load | 16.0 | 64.1 |
| Forest colours (broad, needle, wet), now 180 m tiles, 3.4 and 12.6; 23% vary. The far shade's own two-byte copy (8.4 and 33.6) is gone, it reads the same tiles. Counted, seed 3 | GPU, managed | 13.4 and 5.0 | 54.2 and 21.0 |
| Tones texture; the biome byte now also names the variant and a 128-entry table gives the tone | GPU, and as much managed during load | 16.8 | 67.1 |
| Whole grids of forest, water level, beach and plume, four bytes a cell each, built at load to cut the 180 m tiles from; the ground bake now stores the finished tiles. Counted from array sizes | managed, during load only | 67.1 | 268.4 |
| Leaf painter's four float planes and its colour mips; the texture file now stores the finished pixels, one native buffer of 22.4 while loading. Counted from array sizes | managed, during load only | 89.5 | 89.5 |
| Ground id texture, one byte a cell with mips, now 180 m tiles (2.2 and 7.7). Counted, seed 3 | GPU, and as much native during load | 5.6 | 22.3 |
| Biome texture, one byte a cell, now 180 m tiles (1.2 and 4.3). Counted, seed 3 | GPU, and as much native during load | 4.2 | 16.8 |
| Canopy tiles at the grid step, now 11.25 m at every world size (4.7 at both sizes). Counted, seed 3 | GPU, managed | 4.7 | 17.4 |
| Shared noise kept in static fields after its upload, as floats and as halves. Counted from array sizes | managed | 14.0 | 14.0 |

### Spare terrain meshes

- **Cause:** loading filled the pool from a fixed table per 1000 ring nodes. About 250 of those meshes went to size classes 5 to 8. Seed 3 draws 480 to 577 meshes, nearly all in classes 1 to 4, and a small chunk may only take a mesh up to two classes larger. So the big ones sat unused while travel still made new small ones.
- **Rule now:** nothing is made ahead. Each class keeps at most 16 spare meshes plus half as many as it has in use; past that a freed mesh is destroyed.
- **Spare memory:** 350 MB at 2048 and 346 at 4096 before, measured. After: about 165 MB at most, simulated from a recorded 2048 travel trace, not measured yet.
- **Counters:** the `terrain mesh pool` status line gives created and spare per class, MB spare and live, misses and destroyed. The travel table gives chunks applied, meshes made and destroyed per leg.

`footprint-unity.sh` stops its capture when the world is not ready 4 minutes after the first wait line, or when Unity's private memory passes 1.5 times the last good run of that seed and size. It prints which. Good runs are recorded in `stabby-footprint-peaks.tsv` in the git common dir.

### The second EditGrid

| Copy | Starts | Items at 2048 | Items at 4096 |
|---|---|---|---|
| `GroundData.EditStart`, `EditItems` (native) | 0.52 | 0.66 | 0.76 |
| `ObjectField.EditBins` (managed) | 0.52 | 0.66 | 0.76 |

- Both come from the same edits with the same world size, so they share one build: `Ground.Fill` copies its grid into the blob and hands it to `ObjectField`.
- Sharing the memory needs an adapter from the blob to the managed reader, for 1.2 MB. Not worth it by itself.
- The edits cost more: `Edits` (blob and managed) is 7.4 MB twice, and ObjectField filters it into two more lists of 5.3 MB each.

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
- Unity native, managed and GPU: see the measured table above.
- Generation peak: working set 1.9 GB, heap 472 MB.
- Bake peak: working set 3.6 GB.
- Load: 352 ms in the CLI.

## Inventory, ranked by waste plus duplicates

Sizes are in MB on seed 3. The 4096 column is measured by the CLI except for Unity-side sizes, which `footprint-unity.sh` measures. Waste = size x (1 - occupancy), plus any extra copies.

| # | Structure | Owner, where it lives | Life | Occ. | 512 | 2048 | 4096 | 8192 proj. | Waste 2048 | Why dense |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | Beach (float N²) | TerrainLookData, WaterLevel.G in shore tiles (no longer saved since fp-coast) | CPU and GPU | 24% | 1 | 16 x2 copies | 64 x2 | 256 x2 | 44 | grid lookup; it is just `Smoothstep(seaCells)` |
| 2 | Offsets, strata (float N²) | GroundData.Offset, TerrainLookData.Offsets, strata offsets texture | saved, CPU x2 and GPU | 100% | 1 | 16 x3 | 64 x3 (1 measured) | 256 x3 | 32 (copies) | real everywhere; largest packed disk item (17.5 MB) |
| 3 | Forest weights (RGBA8 N²) | TerrainLook static byte[], FarShade NativeArray, GPU texture | runtime | - | 1 | 16+16+21 | 64+64+85 | 256+256+340 | 32 (copies) | the CPU copies stay after upload |
| 4 | Lake level (CellMap of level bits) | `Detail.LakeLevels`, GroundData.LakeStart/LakeLocal/LakeLevel | built at load | 99% | 0.02 | 0.26 | 1.4 | 4.8 | 0 | sparse since fp-lake (was a 16 MB float N² at 1%) |
| 5 | `_StabbyPlume` (RGBA8 N² RT) | TerrainLook.Field / WaterQuery.Plume | runtime GPU | <1% | 1 | 16 | 64 | 256 | 16 | world-UV sample; only river-mouth boxes matter |
| 6 | seaCells, coast distance (float N²) | GeneratedWorld, filled by `Shed()` | runtime | 25% | 1 | 16 | 64 | 256 | 12.3 + duplicate of #1 | its only play-time reader is `WaterQuery.Grows` near the sea |
| 7 | Relief (uint N²) | Detail.arrays, GroundData | saved | 23% | 1 | 16 | 64 | 256 | 12.6 | grid lookup |
| 8 | Amp (float N²) | Detail.arrays, GroundData | saved | 24% | 1 | 16 | 64 | 256 | 12.5 | grid lookup |
| 9 | River piece index (ranked CellMap of river cells, Items int) | Detail.arrays, GroundData PieceSlot/Bits/Base/End/Items | saved | 100% | 0.3 | 0.4 + 6.8 | 1.4 + 43 | about 5 + 280 | 0, but Items grows x6 from 2048 to 4096 | per-cell candidate list |
| 10 | RockBlocks (byte, kinds x tone blocks) | Detail.arrays | saved | 9.3% | 0.3 | 5 | 5 | 20 | 4.6 | coarse grid, O(perimeter) |
| 11 | Bare, Rest (byte N²) | Detail.arrays, GeneratedWorld | saved | 13% | 0.25 each | 4 each | 16 each | 64 each | 3.6 each | grid lookup |
| 12 | FeatureEdit slab/fall payload, 104 B of 192 B | Ground.Edits, GroundData.Edits | saved | 68% of edits use it (46% at 512) | 4.9 | 6.5 | 4.3 (all records) | about 13 | 2.1 | one struct for every shape |
| 13 | Dunes (ushort N²) | Detail.arrays | saved | 0 on seed 3; dense N² once any dune exists | 0 | 0 or 8 | 0 or 32 | 0 or 128 | up to 8 | per-cell pack |
| 14 | Ground, Sea (byte/bool N²) | GeneratedWorld | saved | 25% | 0.25 | 4 each | 16 each | 64 each | 3.1 each | grid lookup; small |
| 15 | Height, Hard (N²) | GeneratedWorld/GroundData, Detail | saved | 100% | 1 / 0.25 | 16 / 4 | 64 / 16 | 256 / 64 | 0 | real everywhere; keep dense |

### Generation and bake only (freed before play)

| Structure | 2048 | 4096 | 8192 proj. | Notes |
|---|---|---|---|---|
| RockMass (`W.Rock.*`, 13 fields) | 194 MB | 769 MB | 3.1 GB | fully used; dropped by WorldFile.Read |
| Sketch grids (Plateau, Cliff, Beach, Valley, ValleyRun, Coast, Uplift, Land, Landmark) | 126 MB | 503 MB | 2.0 GB | 1-26% occupied; **rebuilt on the client** (see below) |
| Water grids (LakeCover 0%, LakeId 1%, DischargeM3s, WaterSurface, Receiver, IsRiver) | 90 MB | 358 MB | 1.4 GB | dropped by `ShedGrids` |
| GeoFields (Fertility, SoilM, toWater, Rock) | 55 MB | 218 MB | 0.9 GB | bake only |
| SlabPieces cache | 4.5 MB | 5.0 MB | O(features) | bake only |

## Findings on the suspects

- **Lake level**: confirmed. A 16 MB dense float at 1% occupancy, built at load from data that is already sparse.
- **`_StabbyPlume`** (since stored as 180 m tiles, 0.2 MB at 2048): confirmed. 16 MB at 2048 and 256 MB at 8192, for a handful of mouth boxes.
- **Dunes**: not seen on seed 3, which has no desert dunes. Any world with one dune pays a full ushort N² (8 MB at 2048).
- **Beach and sea distance**: confirmed. The same fact is held four times (seaCells, Beach on disk and CPU, TerrainLookData beach, WaterLevel.G). `BeachGrid` recomputes the exact CoastDistance that `Shed` already computed. TerrainLookData now holds it as 180 m tiles, 0.8 MB at 2048.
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
   - Status (launch-work): the shore tiles (level and beach) are stored with the ground bake and the blob's beach tiles are cut from them, so no whole beach grid is built at load.
2. **Sparse lake level** (World Detail, GroundData)
   - Change: replace the dense LakeMask/LakeLevel with per-lake levels plus the existing `LakeCells` CellMap, or fixed 32-cell tiles that are null when no lake is present.
   - Saving: 16 MB at 2048, 256 MB at 8192. Load also gets faster (no N² fill).
   - Risk: one bin lookup per near-field sample. Benchmark NearField sampling ns before and after, and keep the dense form if it is more than 2x slower.
   - Status (fp-lake): done. One CellMap holds cover and lake cells with their level, read by `NearField.LakeLevel` in both World and Unity. At 2048 the lake level is 0.26 MB instead of 16 MB in managed and in blob memory. A lookup costs 6.6 ns instead of 0.45 ns (15 ns inside lakes), but a whole `NearField.Sample` stays at 0.66-0.80 us against 0.66-0.67 us, within run noise, so sparse stays.
3. **Plume as a mouth atlas** (shader-lane card)
   - Change: a small texture per river mouth (or a 1/8-resolution RT) plus a mouth list.
   - Saving: about 15.7 MB VRAM at 2048 and 250 MB at 8192.
   - Risk: a shader change, so it needs the shader owner.
   - Status (launch-work): done with the shared 180 m tiles instead of a mouth list. The tiles are stored with the ground bake, 0.18 MB raw at 2048.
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
   - Done for a world read from a map file: the crater and oasis pools, the only readers in play, take the stored volcanoes and mesas, and the sketch is built only if something asks for it.
   - Left: a client without a map of its own rebuilds it after the chunk sync. Save Ranges, Landmasses, Shores, Highlands, Caves and the landmark list (a few KB) in the file, and drop `SketchInBackground(true)`.
   - Saving: a transient 120 MB at 2048 (1.9 GB at 8192), plus the sketch CPU time at load.
   - Risk: a file format bump, but no generator change.
8. **Compact FeatureEdit payload** (World, GroundData)
   - Change: move the 13-ulong slab/fall payload to a side table indexed from the edit.
   - Saving: 2.1 MB at 2048. Low priority.
9. **Offsets on disk as half** (WorldFile)
   - Saving: about 8 MB of the 17.5 MB packed.
   - Risk: it changes stored values by under 1 mm. It needs Zach's call, because it alters the look within rounding.
10. **Bounded residency for N² textures at 8192** (later)
    - Change: clipmap or streaming of Forest, Tones and strata offsets.
    - Only when 8192 becomes a target: about 1.2 GB VRAM at 8192 against about 75 MB at 2048.

## Against rule 16

| Structure | Verdict | Clause |
|---|---|---|
| Height, Hard, Offsets (one copy) | ok | dense, about 100% real |
| Beach / seaCells / WaterLevel.G | breach | one copy |
| Offsets, 2nd and 3rd copies | breach | one copy |
| Forest, CPU copies | breach | one copy, bounded residency |
| Lake level | ok since fp-lake | sparse |
| `_StabbyPlume` | ok since the 180 m tiles | sparse |
| Relief, Amp, Bare, Rest, RockBlocks | breach until a speed number is given | dense at 9-24% |
| Dunes | breach | a local feature pays world-wide |
| River piece index | starts ok; items keep a measured speed reason | per-cell lists, superlinear |
| FeatureEdit slab/fall payload | breach in letter, small in bytes | optional payload |
| Sea, Ground masks | ok | categorical; every cell holds an answer |
| Climate, Biome, Variant node grids | ok | regional facts stored coarse (45 m) |
| Forest, Tones, strata offsets, Slopes, Bed GPU textures | breach at 8192, minor at 2048 | bounded residency |
| Client sketch rebuild, strata/beach/blocks/wall fallbacks | breach | generation-only rebuilt in play |

### Where the wording misfits what was measured

**Too loose:**
- "Most cells hold real data" has no number. Use non-default occupancy of at least 50% at 2048, as `stabby footprint` reports it.
- "Real data" needs a definition: the value differs from what the sampler returns without the field. Categorical masks (Sea, Ground) count every cell.
- "Jumps" has no number. Use more than 10% per structure, or any new O(cells) array.
- "Regional facts are stored coarse" has no test. Suggest: a field whose values change over less than 1% of adjacent cell pairs is regional.
- "How it scales" should be the growth per 4x side that the footprint command prints. That catches superlinear cases like river Items (x41).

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

**Daily footprint count (rule 15):** `tools/scripts/footprint-daily.sh`, compared in `tools/Stabby.Cache/FootprintLog.cs`.
- Worlds: seed 2 at 256 and 512 for the growth, and seed 24 at 256. Together they hold 78 of the 87 feature kinds that a survey of 48 seeds at 256 and 16 at 512 found (generator 485). 80 s on a busy machine.
- Kinds they lack: animal gin, cave bridge, crossroads town, fresh lava, fumarole field, hall cave, hall pool, height town and obsidian cave. No surveyed seed holds a cave lava pool or a sunken temple. The run prints this list each day.
- Seeds 6 and 30 at 256 in place of 24 would hold 82, but took 92 to 94 s against the 90 s budget.
- WARN lines: a row that is new over 64 KB, a row or work counter that grew more than 10%, a row whose growth class changed, and a row that starts to follow the cells against this rule.
- Rows that already broke the rule share one WARN line until they are fixed. Rows that are gone share one plain line.
- Growth classes per 4x side: features under x2.5, edges under x8, cells under x20, faster from x20.
- A row that follows the cells must be on the `Dense` list with its reason. The occupancy comes from the walker, so a listed field under half held warns too.
- Dunes grow in no ordinary world tried: 48 seeds at 256 and 16 at 512, and 40 more at a fifth of the rain. Only the desert sandbox in the tests holds them, so the daily cannot see the dune field.
- Unity native and GPU bytes come from `footprint-unity.sh`, on demand.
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
- `GeneratedWorld.SketchInBackground(true)`, called from the client map sync when the client has no map of its own: a full `WorldSketch.Generate` on the client, about 120 MB transient at 2048.
- TerrainLook strata: `RockMass.Of(w).BandOffsets` runs when offsets are not passed in (215 MB at 2048 if it fires).
- `ViewBake.Rebuilt`: builds the stored view (node height ranges; canopy, plume and shore tiles; about 2.3 s at 2048) when the file has none or other code baked it, and the terrain field job samples the near detail itself. Counted as `view-rebuilt`, and the terrain line says `view rebuilt`.
- TerrainLook.Strata: `GeoFields.RockBlocks` when stored blocks are missing.
- TerrainLook: `WallDetail.Field` when the stored wall field is missing.
- `Shed()`: computes seaCells (CoastDistance) and the WeatherGrid at load. Both are kept for play.
  - Weather is small (64 KB).
  - seaCells is a 16 MB duplicate of Beach (proposal 1).
- Fast-travel debug (Warp) loops over Biome and Sea at warp time. This is acceptable as an excused warp hitch.
