# ECS and data ownership audit (world density)

Base: main at bf2e9d63. Everything below comes from reading the code, plus one throwaway xunit count
over `ObjectField` (not committed). No play-mode profiler run was made. Section 3 is
reasoned from code. GPU and frame timing belong to b/density-bench.

## World scale facts

- The map is always 23040 m across (`WorldConfig.MapMeters`, src/Stabby.World/WorldConfig.cs:10). `Size` only changes the cell size.
- A chunk is 64 cells (src/Stabby.World/Chunks.cs:10). In the game (`Bootstrap.Size = 2048`, unity/Assets/Game/Bootstrap.cs:54) that gives 11.25 m cells, 720 m chunks and 32 x 32 = 1024 chunks.
- There is no global density knob. Density is `PerHectare` per def, scaled by `biomeDensity` up to `MaxDensityScale = 4` (src/Stabby.World/ObjectDefs.cs:268). "2x" below means every def's rate doubles. Spacing rules would bring in a little less than 2x.

## 1. Static world data

### Who owns what

| Data | Representation | Where |
|---|---|---|
| Placement (coarse) | Managed, bit-packed byte lanes per chunk (`PackedObjects`). Filled lazily under a lock and never evicted. | src/Stabby.World/Objects.cs:23-75, 360-385 |
| Placement (fine kinds) | Recomputed per sub-tile near the eye (`PlaceInto(..., fineLimit)`). Fine reach is the largest fine `spawnReach`. | src/Stabby.World/Objects.cs:248, 407-420 |
| Collision columns | Native `UnsafeList<RegionColumns>` in an `ObjectColumns` singleton. A Burst `RegionBakeJob` builds one region per job. Converted `ObjectInstance` lists are cached per region and never dropped. | unity/Assets/Game/Objects/ObjectColumns.cs:23, 218, 262, 522, 593 |
| Interaction reach rows | `NativeHashMap<int, UnsafeList<ReachRow>>`, built in a Task, never evicted | unity/Assets/Game/Objects/ObjectChunks.cs:357-388 |
| Contact stamps | Native per-chunk `ContactChunk` tables kept inside a window. Chunks that leave the window are evicted. One Burst splat (`ContactSplatJob`, one call site, texel size a parameter) writes two layers from the same tables: the coarse `_StabbyContact` window for distance and a fine `_StabbyContactFine` window around the camera at `TerrainViewDef.ContactFineStep` (8) finer texels. Each is a 1024 x 1024 RGBA32 `Texture2D` plus its native byte array. The fine layer is a second render resource: the coarse texel (0.5 m at default quality) is wider than the soft edge the stamp formula asks for, so near bands were as wide as a texel instead of the object's footprint; a finer texel under the same formula fixes that without a second formula or per-object rule. The formula caps its soft edge at 0.27 m for every object, so no fine band passes about 0.3 m whatever the footprint; the coarse layer resolves what one texel can. `ContactAll` in Contact.hlsl is the only reader and fades fine into coarse over the outer fifth of the fine window; terrain (`ContactGround`) and grass scatter (`ContactAt`) both go through it. The fine window restamps whole, off the main thread, when the camera has moved 15% of its radius, snapped to whole texels; the main thread only uploads. `tools/Stabby.Lint` (`ContactProblems`) rejects a second splat call site or a direct map read outside Contact.hlsl. | unity/Assets/Game/Objects/ContactField.cs:19-74, 118-186, 211-221 |
| Grass | GPU only: compute scatter into structured buffers, then indirect draw. No entities. | unity/Assets/Game/Grass/GrassViewSystem.cs:119-136 |
| Visible objects (static, animated, interactive, structure, foliage) | **One Entities Graphics entity per object part.** Made by `Instantiate` from 4 prefabs while streaming. | unity/Assets/Game/Objects/ObjectView.cs:693-701, 1039, 971 |
| Object lights | One entity per emitter, created and destroyed one by one | unity/Assets/Game/Objects/ObjectView.cs:860-869, 805-808 |
| Terrain | Pooled render entities per mesh (`Spawn`/`Take`). Scales with resident rings. | unity/Assets/Game/Terrain.cs:1980-1995 |
| Creatures | Entities per creature and part, spawned within a budget. Out of scope for density. | unity/Assets/Game/Creatures/CreatureBuildSystem.cs:433, 539-540 |

Each object entity carries:
- `LocalToWorld` (64 B)
- `RenderBounds` and `WorldRenderBounds` (24 B each)
- `MaterialMeshInfo`
- `ObjectColor` and `ObjectFade` (16 B each)
- `ObjectLod` (about 96 B), which includes a full copy of the kind's `Detail.Rule` (11 floats, src/Stabby.World/Detail.cs:260-263) and five mesh ids (ObjectView.cs:33-39)
- for foliage only: `ObjectLeaf`, `ObjectImp` and `ObjectThin`

That comes to roughly 280-320 B per part entity before chunk overhead. The rule and mesh ids are per-def constants copied onto every instance.

**Flag:** static scenery does not need to be an entity per part. Nothing in gameplay reads these entities:
- collision uses `ObjectColumns`
- interaction uses `ReachTables`
- the removed objects of the host-authoritative delta are tracked by id in `ReachTables.Removed`

The entities exist only to feed Entities Graphics and the LOD job. That costs a structural change per spawn and despawn, plus per-entity culling and upload work.

### Counts (throwaway test over `ObjectField.Chunk`, map-wide)

| World | Coarse objects | Parts | Static | Animated (foliage) | Interactive | Structure |
|---|---|---|---|---|---|---|
| seed 14, size 256 (16 chunks of 5760 m) | 1,466,889 | 1,509,576 | 632,725 | 791,307 | 38,569 (68,073 parts) | 4,288 |
| seed 3, size 1024 (256 chunks of 1440 m) | 1,506,395 | 1,543,335 | 776,042 | 694,010 | 34,122 (59,662 parts) | 2,221 |

- There are about 1.03 parts per object. Only interactive defs are multi-part (about 1.75). So "per part" and "per object" are almost the same count.
- Coarse density is about 2,800 objects/km² on average.
- Fine kinds add 2.18-3.57 M per 5760 m chunk and 212-238 k per 1440 m chunk. That is about 65-115 k/km², or 25-40x the coarse density. They exist only near the eye.
- Lights are negligible: 2-4 objects with a light per world.

Estimates for the game world (2048, 720 m chunks, 0.52 km² each):

| | 1x | 2x |
|---|---|---|
| coarse objects per chunk, mean | ~1,470 | ~2,950 |
| coarse objects per chunk, densest (1440 m max / 4) | ~8,700 | ~17,000 |
| fine objects per chunk if fully placed | ~55,000 | ~110,000 |
| coarse objects, whole world | ~1.5 M | ~3.0 M |
| packed placement cache, whole world (~20 B/object) | ~30 MB | ~60 MB |
| `ObjectInstance` copies cached by columns (48 B, 11 fields, Objects.cs:8-13), whole world | ~72 MB | ~144 MB |
| object entities alive | resident reach x density, bounded per frame by `SpawnBudget = 8000` (ObjectView.cs:61) | 2x the 1x figure |

The live entity count is in the `objects:` status line (ObjectView.cs:1258), which reports `liveEntities`. The density bench should record it at 1x and 2x. At about 300 B each, 1 M live part entities would be about 300 MB of chunk data, before Entities Graphics GPU instance data.

The two whole-world cache rows only apply to a long session that visits the whole map: both caches grow with the area visited and never shrink.

## 2. Recurring per-frame work

Burst `ISystem`:
- `ObjectLodSystem` (ObjectView.cs:1265)
- `CreatureAnimSystem`, `CreatureHostSystem`
- `LightBudgetSystem`
- `ServerChunkStreamSystem` and `ClientChunkReceiveSystem` (MapStream.cs:67, 159)
- the `Players` systems
- `WakeEmitterSystem`
- `ServerWarpSystem`

Managed `SystemBase`, each with a reason in lint-allow.txt:
- `ObjectViewSystem`, `ObjectColumnsSystem`
- `ServerObjectDelta` and `ClientObjectDelta`
- `ContactFieldSystem`, `GrassViewSystem`, `TerrainViewSystem`
- `CreatureBuild` and `CreatureDraw`
- `LightPresenter`
- `ServerMap` and `ClientMap`
- `ClientView`, `Shelter`, `ShadowView`, `WakePresenter`, `Precip`, `DayNight`, `CaveDark`, `DrawSubmit`, `PlayerLight`, `ClientInput`, `WarpSystem`

| Work | Thread | Scales with | Ref |
|---|---|---|---|
| `LodJob` (IJobEntity, parallel) over **every** live object entity. Always writes `ref ObjectLod` (Decision). Uses random-access `ComponentLookup` reads and writes for Mmi, Fade, Leaf, Imp and Thin. | Burst jobs | spawned entities within spawn reach, not visible ones | ObjectView.cs:1284-1347 |
| `LoadChunks` unload pass over all `across²` chunks | main | world chunk count (1024 at 2048) | ObjectView.cs:875-891 |
| `LoadChunks` pick loop: rescans all chunks for each pick (up to `Collectors = ProcessorCount/4`, line 165), calling `RectDistance`, `Grows` and `FineStale` | main | world chunks x picks | ObjectView.cs:892-915 |
| `Spawn()` loop over wanted tile keys | main | tiles in reach x defs | ObjectView.cs:976-1020 |
| `ScanJob` over spawned keys and per-def tile rectangles | Burst job | tiles in reach | ObjectView.cs:1073-1107 |
| `ObjectColumnsSystem` near/free/want loops, plus a `GatherSpots` job | main + job | resident regions, players | ObjectColumns.cs:422-492 |
| `Kill`/`Alive`: linear scan of a region's `Owners` for each delta | main | objects per region | ObjectColumns.cs:283-301 |
| `ObjectInteract`: temp ECB created and played back every frame, even when empty | main | per frame (small) | ObjectInteract.cs:123, 146, 321, 352 |
| `ReachTables.Ready`: `want.Contains` (O(n²)) plus `want.ToArray()` when chunks are missing | main | chunks asked for | ObjectChunks.cs:379-384 |
| Contact window evict/missing loops; texture upload only when a layer's window moves (coarse and fine each on their own step) | main | window chunks | ContactField.cs:146-186, 223-239 |
| Grass: one hash over the near mesh list, then GPU dispatch and indirect draw | main (thin) | near terrain meshes | GrassViewSystem.cs:164-172 |

Only `LodJob` grows with object count every frame. The `LoadChunks` scans grow with world size even when nothing streams.

## 3. Allocations and structural changes (reasoned from code, no profiler run)

Steady play, standing still:
- No per-frame structural change in object code: spawn and despawn only happen when the tile sets change.
- `ObjectInteract` plays back an empty temp ECB twice a frame (ObjectInteract.cs:146, 352). This is cheap, but it is a sync point.
- `LodJob` writes `ObjectLod` through `ref`, so every chunk's `ObjectLod` change version bumps every frame. Any future change filter on it would never skip.
- Lookup writes are guarded by an inequality, so `Fade`, `Mmi`, `Leaf`, `Imp` and `Thin` only bump chunks whose values actually change. At fade borders that is many chunks per frame, and each one triggers an Entities Graphics re-upload for that chunk.
- Main-thread GC: no recurring allocation found in object `OnUpdate`. Status strings are `Func`s, evaluated only when shown (ObjectView.cs:1258). `PoolStatus` builds a string with `string.Join` each time it runs (Terrain.cs:1960).

Streaming (moving):
- `EntityManager.Instantiate(prefab, count)` for 4 groups per spawn pass (ObjectView.cs:1039).
- `DestroyEntity(array)` per despawn pass (ObjectView.cs:971).
- Both are bounded by 8000 entities and 2.5 ms per frame. They are batched, but they are still structural changes, and their count grows linearly with density.
- Re-collect happens when the camera moves past half the fine slack (`FineStale`, ObjectView.cs:924). Fine objects are 25-40x denser, so each re-collect respawns a large tile set.
- Lights: one `CreateEntity` plus `AddComponentData` per emitter, and a `new List<Entity>` per loaded chunk (ObjectView.cs:862-869). They are destroyed one by one with an `Exists` check (805-808). This is rare at today's light counts.
- Allocations in Tasks, off the main thread but still on the GC heap:
  - `Collect` rents a pooled list (good). It allocates 5 Persistent NativeArrays per chunk collect (ObjectView.cs:743-765).
  - `LightsIn` allocates `List<LightEmitter>` (ObjectView.cs:798).
  - Columns `Convert` allocates through `field.SolidInto` (ObjectColumns.cs:616-631).
  - The reach and contact builders allocate a `List<(int, ...)>` per batch (ObjectChunks.cs:387, ContactField.cs:204).
  - `ObjectField.ChunkWithFine` and `Chunk` return fresh arrays (Objects.cs:333-341). These are used by tooling and tests, not the view.
  - A full GC triggered by Task garbage still stops the main thread.
- Creatures: `ECB.Instantiate`, `AddComponent` and `DestroyEntity` on retier (CreatureHost.cs:485, 670-678; CreatureBuildSystem.cs:312, 414, 433). These are bounded by the creature budget and do not scale with object density.

## 4. Prioritised improvements

| # | Change | Expected effect | Risk | Size |
|---|---|---|---|---|
| 1 | Move per-def LOD constants (`Detail.Rule`, the five mesh ids, `Impostor`, `Thin`) out of `ObjectLod` into a per-def `NativeArray` or blob indexed by a `ushort Def`. Keep only `Radius` and `Decision` per entity. Split `Decision` into its own component, so the always-written state is small and `ObjectLod` stays read-only. | About 70 B less per entity (roughly 25%). `LodJob` reads less memory. The `ObjectLod` version stops bumping every frame. | Low. No look change: the same values are read from a table. | S-M |
| 2 | Stop `LoadChunks` from scanning all 1024 chunks every frame. Keep a candidate ring (chunks within `ring x UnloadReach` of the camera) and do the unload and pick passes only on that list. Collect all picks in one pass instead of one rescan per pick. Move the scoring into a Burst job if it is still hot. | Main-thread cost scales with resident chunks instead of map size. Removes the pick rescan multiplier. | Low. Pick order must stay nearest-first. | S |
| 3 | Make `LodJob` chunk-level. Iterate with `IJobChunk` and typed `ComponentTypeHandle`s instead of five random-access lookups. Skip whole chunks by a per-chunk bounds/screen-size test, using the chunk's world bounds that Entities Graphics already keeps. | Linear memory access. Chunks of entities that are all far or all culled skip the per-entity math, so cost tends toward visible objects rather than spawned ones. | Medium. The hysteresis state must still advance for skipped chunks, or it must reset on re-entry with the shared crossfade. | M |
| 4 | Replace per-part entities for fine kinds (and, later, static foliage and scatter) with GPU instance buffers per tile and def, drawn with `BatchRendererGroup` or indirect draw like grass. LOD and fade would be computed in a compute pass. Interactive objects and structures stay as entities. | Removes most streaming structural changes and most of the per-frame `LodJob` work. Fine kinds are 25-40x the coarse count, so 2x density stops meaning 2x entities. | High. Shadows, impostor blend, wind and contact all have to match the current look, and it needs b/density-bench numbers first. | L |
| 5 | Evict `PackedObjects` chunks and `ObjectColumns` instance lists beyond a reach-based radius, or keep columns from the packed lanes instead of 48 B `ObjectInstance` copies. Evict `ReachTables.Chunks` the same way. | Memory stays bounded by the area around players, not the area visited. That saves about 100 MB at 1x and 200 MB at 2x after a full-map tour. | Low-medium. Recompute cost on return, and the delta ids must survive eviction (`Removed` is separate, so they do). | S-M |
| 6 | Batch light entities: one `CreateEntity(archetype, n)` plus a `SetComponentData` job, and `DestroyEntity(NativeArray)` on unload. Keep a native list per chunk instead of `List<Entity>`. | Removes the per-emitter structural changes and the GC list. Matters once towns carry many lamps. | Low | S |
| 7 | Skip the temp ECB in `ObjectInteract` when there is nothing to apply. Replace `want.Contains` in `ReachTables.Ready` with a `HashSet` or a scratch native set. | Removes two playback sync points per frame and an O(n²) scan. | Low | XS |
| 8 | Pool the per-collect Persistent NativeArrays in `Collect` (ObjectView.cs:743-765) and `LightsIn`'s list. | Less allocator churn during streaming. | Low | S |

Measurements to ask b/density-bench for, at 1x and 2x:
- `liveEntities` and `LastDespawned` from the `objects:` status line
- `chunksHeld`
- `recollects`
- Entities Graphics chunk upload counts

Those numbers would confirm items 3 and 4 before anyone commits to the larger item 4.
