# Near-terrain surface cache

Status: design for Zach's review (12-18). Approved idea 12-18; implementation
starts after b/near-shader and b/rock-noise-tex merge.

## Why

The near terrain pixel (`VertexLit.shader` pass 0, `TmEvaluate` in
`TerrainMaterials.hlsl`) is ALU-bound: 57 temps, 21,364 static instructions,
47 samples, 791 flow ops. It rebuilds the full procedural material every pixel
every frame, although the material only changes when the player moves or the
ground is edited. Desktop (RTX 5070 Ti, 1080 lines, seed 3): near detail costs
3.94 ms of a 10.61 ms river frame and 1.76 of 5.59 in town. The 2016 laptop
runs about 175 ms a frame.

The cache renders the material once into world-aligned rings around the player
(a clipmap) and the frame shades from it plus lighting. It is our own small
virtual texture, built in code (rule 11).

## 1. What is cached and what stays per frame

Split today's fragment into two shared functions:

- `TerrainSurface(Varyings, fp) -> SurfaceOut`: everything that depends only
  on position, vertex attributes and world textures. `TmEvaluate`, the road,
  mud, peat, sinter, glass and field blocks, `TmWetten`, `ContactGround`, and
  the shadow jitter offset `sj`.
- `TerrainLight(SurfaceOut, ...)`: main light and shadows, ambient, cave light,
  local lights, sheen, glints, fog, and the grass wind gust.

`SurfaceOut` is what the cache stores:

| Target | Format | Channels |
|---|---|---|
| A | RGBA8 sRGB | albedo (after wetness and contact), roughness in A (linear) |
| B | RGBA8 UNorm | detail normal delta xz (relative to the baked mesh normal), grass weight `tmGrass`, glint weight |
| C | RG16 UNorm | surface height (page-relative), packed shadow jitter `sj` (2 x 8 bit) |

12 bytes per texel, 16 with three mip levels. The normal is stored as a delta
from the mesh normal and re-applied to the live mesh normal, so LOD morphing
and stitching stay smooth.

Per frame, always live: sun, shadows, cascades, ambient, cave darkness
(`i.sky`), local lights, sheen and glints (view-dependent), fog, and the grass
gust (`WindGust` x cached `tmGrass`). Wetness is static today (water level
texture plus position noise), so it is cached. A future rain or tide
modifier goes in `TerrainLight`, never in the bake.

The bake also fixes the footprint. Ortho derivatives give `fp` = texel size, so
`OrgFade` drops exactly the octaves finer than the texel and the cache is
band-limited by the existing fade code.

## 2. Clipmap layout

One `Texture2DArray` per target, one slice per ring. Ring k has texel size
`t0 * 2^k` and covers `N * t_k` metres, centred on the player, stored
toroidally: `uv = worldXZ / (N * t_k)` with a wrap sampler. The data never
moves; only the bake writes newly entered pages. Pages are N/8 texels square,
power-of-two sized, so mips never straddle pages.

| Tier | N | Rings | t0 | Outer ring | Memory (3 mips) |
|---|---|---|---|---|---|
| low | 1024 | 5 | 2.0 cm | 32 cm texels, 328 m across | 84 MB |
| standard | 1536 | 5 | 1.33 cm | 21 cm texels, 328 m across | 189 MB |
| high | 2048 | 6 | 1.0 cm | 32 cm texels, 655 m across | 402 MB |

Sizing: at 1080 lines and 60 degrees FOV a pixel is about `1.07e-3 * d` metres
across. At a ring's outer edge (`d = N t / 2`) that is `0.55 t` for N=1024 and
`1.1 t` for N=2048. Low is up to 2x softer than a pixel at ring edges, standard
1.2x, high matches. Default tier by VRAM: under 4 GB low, 4-8 GB standard,
8 GB and up high. A 6 GB card gets standard: 189 MB, about 3% of VRAM.
Rule 12: ring choice and the cache-only tile range are screen sizes (`fp`
against `t_k`, `Detail.Reach`), never fixed metres. The table's metres are
only the storage each tier holds.

## 3. Steep faces, cliffs and caves

A top-down cache stretches texels by `1/n.y` and holds one surface per column,
so it fails on cliff faces, overhangs and cave floors under a roof. Vertical
projections do not help: opposing canyon walls land on the same plane.

Fallback: **live evaluation with the same `TerrainSurface`**, chosen at two
levels:

- **Per tile (material choice).** The mesher already knows each tile's slope
  range and whether a cliff, cave or carve edit overlaps it. Flat tiles
  (`max slope < 0.75 n.y` and no 3D edit) fully inside the outer ring get the
  **cache-only variant**: no material code, so low registers and full
  occupancy. Other tiles keep the **full variant** with a cache branch.
  Terrain already picks a material per tile (`MaterialMeshInfo(Tier(...))`).
- **Per pixel (full variant only).** Use the cache when mesh `n.y >= 0.75` and
  `|h - cachedH| < 0.15 m + 0.5 t_k`. Otherwise evaluate live. Blend between
  `n.y` 0.65 and 0.75.

Later option, if cliffs dominate the remaining cost: a per-tile unique-UV atlas
for meshed-in cliff tiles (charts built by the mesher). Not in this plan.

## 4. Refresh

The bake is a new `SurfaceCache` pass in `VertexLit.shader`: the same `vert`
and `TerrainSurface`, writing three MRTs instead of lighting. It draws the
resident tile meshes that overlap a page with a top-down ortho matrix and the
page's toroidal viewport. The cache stores what the player would see: the same
meshes, attributes and code.

**Budget per frame**, in texels (the GPU marker `SurfaceCacheBake` converts it
to ms): low 128k, standard 256k, high 512k. Walking at 5 m/s needs about 20k
texels a frame at 60 fps (standard). Riding at 15 m/s needs 60k, falling or
flying at 50 m/s about 200k.

**Priority**, highest first:

1. Edit-dirty pages in rings 0-1 (baked the same frame).
2. Pages entering a ring's window: inner rings first, then by velocity
   direction.
3. Edit-dirty pages in outer rings.
4. Pages whose meshes became finer since their bake (the CPU page table keeps
   each page's baked-from level).

A ring recentres only after its incoming page row is baked, with a half-page
hysteresis. Until then pixels use ring k+1, which is coarser but valid. Over
budget the cache gets softer; it never stalls and never shows holes.

**Edits.** One hook: every `TerrainWrite` applied in `Terrain.cs` (Kind 2 mesh
writes carry `Box`, Kind 1 stitch changes) marks its xz box dirty. Contact
texture updates (objects placed or removed) mark their box dirty too. Digging
and any later runtime edit go through the same mesh rebuild, so they need no
code of their own.

**Warp and fast travel.** Flush, recentre all rings and bake every page before
the reveal fade. Standard is 11.8M texels: about 20 ms on the desktop and about
0.3 s on the laptop (see section 9). This fits the launch-to-playable target.

**Origin snap.** `OrgOrigin` snaps every 1024 m. Some material noise reads the
origin-relative `wp.xz` (`TmWet`, the shore `sh` noise), so its pattern jumps
at a snap. Step 1 moves those calls to absolute `wa`. Until then, an origin
snap flushes the cache.

## 5. Seams and filtering

- **Between rings:** sample ring k, and in its outer 32-texel band blend
  toward ring k+1 by distance, as classic clipmaps do. Only band pixels pay for
  two sets of taps.
- **Ring choice:** `k = max(log2(fpMinor / t0), log2(fpMajor / (aniso * t0)))`,
  clamped to rings whose valid window contains the pixel.
- **Against live and far terrain:** the outer edge sits where a pixel's `fp`
  is about `t_K`. There the live material, evaluated at `fp ~= t_K`, gives
  nearly the same output as the bake, because it is the same function at the
  same footprint. Tiles in the outer ring's last band use the full variant and
  fade the cache weight to 0, so the hand-over to the existing mid and far
  materials (`STABBY_TERRAIN_FAR`) is a blend, not a cut.
- **Steep blend:** the `n.y` 0.65-0.75 blend above, in full-variant tiles only.

## 6. Mips and anisotropy

- Three mip levels per ring: base plus two coarser. Coarser still means the
  next ring.
- Mips are box-filtered per page after its bake.
- Normal mips fold the normal variance into roughness (Toksvig), so distant
  ground does not turn glossy.
- Anisotropic filtering: 4x on low, 8x on standard and high, with trilinear
  filtering inside a ring.

## 7. One implementation

- The live path and the bake call the same `TerrainSurface`. The bake only
  sets `fp` (ortho derivatives) and a view direction of straight up, which
  turns rock parallax off.
- Cached reads go through one `SurfaceCacheRead(xz, fp) -> SurfaceOut`.
  `TerrainLight` cannot tell a cached surface from a live one.
- No material term is written twice. A later fine band near the camera
  (step 4) uses the same octave functions with complementary weights:
  `W(fp) - W(texel)` live, `W(texel)` baked. The two sum to today's
  `W(fp)`.

## 8. Risks

| Risk | Mitigation |
|---|---|
| Popping when a page re-bakes (LOD finer, edits) | Edits are meant to show. LOD re-bakes go at priority 4, from the finest mesh only. Cross-fade over 4 frames if shots show it. |
| Softness under 10 m (ring 0 magnified up close) | Step 4 adds a live fine band, ring 0 only. Measure before deciding. |
| Memory on 6 GB GPUs | Standard tier is 189 MB; tiers chosen by VRAM; budget line in the frame tool. |
| Refresh stalls (warp, wide edits, origin snap) | Texel budget per frame, ring k+1 as the fallback, full bake only behind the warp fade. |
| Full-variant tiles still pay register pressure | The per-tile split keeps flat tiles on the cache-only variant. Step 3 measures the full-variant share per view. |
| Bake draws need tile meshes outside Entities Graphics batching | Step 1 checks that the non-DOTS variant of the pass compiles and draws, or uses a culled ortho camera instead. |
| First-use shader compile hitch | Add the pass to the existing warm-up (`ShaderCompileTime`). |

## 9. Estimated gain

Assumptions:

- The cached pixel costs about 3 array taps plus decode. That is the
  detail-off path (`_StabbyDetailOff`) plus 0.15-0.25 ms at 1080 lines on the
  desktop.
- Full-variant (steep or 3D) tiles cover 20% of near-terrain pixels in the
  river view and 5% in town. They keep their full cost.
- A bake texel costs about what a near pixel costs: about 1.5-2 ns on the
  desktop (3.94 ms over 2.07M pixels, overdraw about 1.3). The laptop is about
  16x slower (175 / 10.6).

| View (desktop, 1080 lines) | Near detail now | After cache | Frame |
|---|---|---|---|
| river | 3.94 ms | about 1.0 ms | 10.61 -> about 7.7 ms |
| town | 1.76 ms | about 0.25 ms | 5.59 -> about 4.1 ms |
| river, after depth priming | 2.81 ms | about 0.8 ms | 8.36 -> about 6.3 ms |

Laptop: if near detail is about the same share of the frame (37% in river),
about 65 of 175 ms falls to about 15 ms, so the frame is about 125 ms. ALU-bound
older GPUs likely gain more than that share suggests. Refresh while walking is
about 20k texels a frame: about 0.04 ms on the desktop and about 0.5 ms on the
laptop.

## 10. Plan

Each step is merge-sized and measured with `GameCapture.FrameBudget`. Add
budget layer `surfacecache` (toggles `_StabbySurfaceCacheOff`) and GPU marker
`SurfaceCacheBake`.

1. **Split and bake, not yet read.** Split the fragment into `TerrainSurface`
   and `TerrainLight` (look-neutral), move origin-relative noise to `wa`, add
   the `SurfaceCache` pass and a ring-0-only `SurfaceCacheSystem`, and add a
   debug mode that shows cache against live.
   Measure: frame budget unchanged within noise, DXBC instructions within 1%,
   bake ns/texel from the marker, cache-against-live difference shot.
2. **Rings and the read path (full variant).** All rings, the scheduler and
   priorities, ring blending, per-pixel steep and height fallback, and the
   `TerrainWrite` edit hook.
   Measure: near detail with the `surfacecache` layer on and off (river, town,
   canyon), and bake ms per frame on a scripted walk at 5, 15 and 50 m/s.
3. **Cache-only variant and tiers.** Per-tile variant choice, low, standard
   and high settings, VRAM tier default, warp pre-bake.
   Measure: river and town frame and near detail, full-variant pixel share,
   cache MB in the budget line, warp-to-reveal ms. Laptop run if available.
4. **Optional polish.** Live fine band in ring 0, parallax from a relief
   channel, and aniso tuning. Only if the step 3 shots show softness. Needs
   Zach's look check.

## Open questions for Zach

- Tier memory: is 84, 189 or 402 MB acceptable? Which GPU and VRAM does the
  2016 laptop have?
- Slight softness within about 10 m on low and standard: accept it, or plan
  step 4's live fine band?
- Cliffs, caves and overhangs stay live for now. Is a cliff atlas worth a
  later card if they dominate?
- Step 1 moves origin-relative noise to absolute coordinates: a small one-time
  pattern shift in wetness and shore noise. Is that OK?
