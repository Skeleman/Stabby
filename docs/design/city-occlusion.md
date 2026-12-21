# City occlusion in the cull job

Status: design (12-20). Nothing here is built.

## Goal and non-goals

- Goal: in a city street, most buildings, props and interiors behind the nearest walls are hidden. They should cost no draw or vertex work. A small CPU depth raster of nearby solid walls runs inside the existing BRG cull, and pages and instances behind it are dropped.
- Non-goals: GPU occlusion queries, culling terrain chunks, and occlusion in shadow views. Shadows from hidden casters can still land in view, so light views keep frustum culling only.

## Today

- `ObjectInstances.cs` `Cull()` builds the frustum planes and splits. It schedules `VisJob` (parallel over 16-instance pages, a sphere against the planes of each split), then `EmitJob`, and returns the handle without waiting. Camera and light views share it.
- The settlement view draws about 53,000 instances against a 61,000 budget, and about 30,000 shadow instances against 36,000. A Novigrad-scale capital would go far over that, and most of it is behind walls.
- Buildings are boxes from the kit (`StructurePiece` in `Structures.cs`). Walls, roofs and town walls are large opaque pieces. Window and door openings are gaps between pieces (`InnWall` kinds 1 and 2).

## Data

**`OccluderSlab`**: baked, per building variant, 16 bytes. It holds centre (3 halves), half extents (3 halves), yaw (1 byte) and a flags byte. Slabs are merged from a variant's large opaque pieces: wall panels, roof planes, town wall runs. Openings stay open, so a building never hides what can be seen through its own windows. Up to 16 slabs per variant are kept, chosen by area.

| Item | Disk at 2048 | Memory | Occupancy | Per 4x side |
|---|---|---|---|---|
| Variant slabs | about 25 KB (about 100 variants x 16 slabs x 16 B) | same, native | every structure variant | x1 |
| Depth buffer and max-depth mips | none | about 170 KB native (256 x 128 floats plus mips), reused per frame | camera view only | x1 |
| Chosen occluders | none | up to 256 x 64 B, per frame | near the camera | x1 |

These are estimates. They assume today's variant counts plus room for twice as many.

The `occluder` kind in `content/objects.json` holds a screen-size threshold. A slab is drawn into the raster only when its screen size passes the threshold, so graphics quality moves the threshold, as rule 12 asks.

## Flow

All of this is client-only and per camera view. Nothing crosses the network, and nothing is host state.

1. **Choose (job, early in the frame).** Take the structure instances near the camera from the existing instance pages, sort them by screen size and keep up to 256 whose slabs pass the `occluder` threshold. Later, the area grid static layer can feed this step instead of the pages.
2. **Raster (job, inside `Cull`, camera view only).**
   - Transform the slabs and rasterise their front faces into a 256 x 128 nearest-depth buffer at conservative coverage, so a texel counts as covered only when fully inside.
   - Then build max-depth mips.
   - The raster job runs first in the chain, and `VisJob` depends on it. The handle goes back to the BRG with no wait (rule 10).
3. **Test (in `VisJob`).** A page that passes the frustum projects its bounding sphere to a screen rectangle, padded by one texel. The page is hidden when the sphere's nearest depth is behind the mip texel covering that rectangle. Instances in surviving pages get the same test when the page holds more than one building's worth of spread.
4. **Emit.** `EmitJob` is unchanged.

Instances that come out from behind a wall were hidden by real geometry. A corner reveals them in the same frame, so no crossfade is needed and none is added.

## Shared systems reused

- Rule 12: the occluder threshold is a screen size in the kind table. Graphics quality scales it.
- The one cull path: the raster and test live in `Cull` and `VisJob`. There is no second culling system and no per-kind special case.
- Rule 11 kit: slabs come from the pieces that build the variant, so the occluder always matches what is drawn.
- Interiors: interior contents are ordinary instances. They are hidden by other buildings' walls and seen through their own windows, with no special rule.

No per-feature exception is needed.

## Failure modes and how each is caught

| Failure | Caught by |
|---|---|
| A slab outside the variant's solid pieces, or across a door or window | WorldChecks `occluders` invariant at bake: every slab lies inside its source pieces and touches no portal (`interiors.md`) |
| Visible popping from too eager culling | Capture check: the settlement and street views rendered with and without occlusion must match pixel for pixel, apart from noise |
| Occluder cap (256) hit | Rule 15 counter |
| Raster cost too high | Counter for raster time and texels written, reported with the bench |
| Gains smaller than the raster cost | Bench numbers from pages and instances culled per frame decide whether card 3 lands |

## Implementation cards

1. **`occluder-bake`**: `OccluderSlab` per variant from layout pieces, the `occluders` invariant, and the `occluder` kind threshold in content.
   - Touches: `Structures.cs`, `Buildings.cs` reads, `content/objects.json`, `WorldChecks.cs`.
   - Verify: world tests for structures.
   - Depends on: nothing. The portal part of the invariant arrives with interiors card 2.
2. **`occluder-raster`**: choose, raster and page test, camera view only, with counters.
   - Touches: `ObjectInstances.cs` (`Cull`, `VisJob`), a new raster job.
   - Verify: the town bench (instance count and frame time with and without occlusion) and the with/without capture check.
   - Depends on: 1.
3. **`occluder-instances`**: the per-instance test inside surviving pages.
   - Touches: `VisJob`.
   - Verify: the town bench. The card lands only if the bench shows a gain.
   - Depends on: 2.
4. **`occluder-area`**: occluders chosen from the area grid static layer instead of the pages, so buildings in pages that were not loaded still hide what is behind them.
   - Touches: the choose job.
   - Verify: the town bench.
   - Depends on: 2, and area-grid card 2.

## Open questions for the owner

1. **Hills as occluders.** Should near terrain (hills and ridges between the player and a town) also write to the raster? Recommendation: later, as its own card, after card 2's bench numbers. Streets are the measured problem, and terrain occlusion needs a coarse height source the cull job does not hold today.
