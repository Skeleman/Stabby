# Cliff rendering cost

Status: measure-and-design card (12-18), for Zach's review. No shader edits
here: b/near-shader and b/rock-noise-tex are changing the terrain shader now.
Every option below starts after both merge.

## 1. Measurement

GPU timings: **not measured.** The frame-budget capture on the cliff poses
was killed by Claude Code for low system memory (another app held about
29 GB) during the map bake, and by lane rules it was not restarted. The
counts below are static compiled counts instead. Pose file for a later run:
`tools/perf/cliff-poses-seed3.txt` (`canyon`, `nearcliff` from the density
poses, and `slabN/E/S/W` at the RES-22 cliff spot 6263,7866, ground + 3 m).
Run it with `STABBY_CAPTURE_ONLY=framebudget STABBY_BUDGET_POSES=<file>`
and the layers `terrain,detail,strata,walldetail,parallax,parallax2,relief,
wallbeds,rocknoise,micro,shadows` under `slot.sh --alone=gpu`. `canyon` and
`nearcliff` are picked from the world again in every run; the four slab poses
are a fixed place, so check their shots first.

Static counts: `tools/perf/shader-stats.py` compiles `VertexLit.shader`
pass 0 with fxc (`d3dcompiler_47`, ps_5_0, O3) outside Unity and reads the
DXBC STAT chunk. `--pin label:NAME=VALUE` turns a uniform into a constant
so the compiler drops the code a probe bit or switch disables; each label
is one compile. Base on main b40e30bf: 22,394 instructions, 56 temps,
47 samples (Unity reports 21,364 / 57 / 47; close enough for deltas).

Deltas against `zero` (probe pinned to 0, 21,792 instructions):

| Pin | Removes | Instr | Samples | Temps |
|---|---|---|---|---|
| relief (4) | `TmRockRelief` body (beds, joints, plates) | -952 | 0 | -1 |
| walldetail (1) | `TmWallDetail` (wall sets, cracks) | -801 | -1 | +1 |
| strata | wall strata (`_StabbyWallStrataOff`) | -604 | -2 | 0 |
| wallbeds (8) | `TmWallBeds` | -593 | -2 | -1 |
| rocknoise (16) | grain/fine/micro/drift 3D octaves | -568 | 0 | 0 |
| parallax (2) | parallax loop | -7 | 0 | -1 |
| cliffall (31) | all five above | -2,924 | -3 | -2 |
| nodetail | whole `TmEvaluate` | -14,818 | -17 | -24 |

Static counts list a loop body once. The parallax pin barely moves the
count because the loop holds the same `TmRockRelief` the relief pin removes;
at run time a near cliff pixel evaluates it up to **4 times** (iters 3,
`k <= 3`). The dynamic cliff pixel is therefore about
`4 x 950 + 800 + 600 + 600 + 570 ≈ 6,400` instructions of cliff-only work,
on top of the shared rock base. That is close to half of the full
`TmEvaluate` (14,800 static, which also holds coat and floor branches a
wall pixel skips). Parallax relief alone is about 60% of the cliff work.

Estimated time: rock costs 1.13 ms of the river frame (near detail 3.94 ms)
with rock on a fraction of the screen. On a view filled by a near cliff,
the cliff-only work is estimated at **2-3 ms** at 1080 lines on the 5070 Ti,
about 1.5-2 ms after rock-noise-tex (which cut rock ~40%). Confirm with the
pose run.

`TmRockRelief` is built from about 17 `OrgNoise2` calls plus hashes per
call; `TmWallBeds` adds two more and its own hashing. rock-noise-tex moved
the 3D octaves (`OrgRLN3`, `OrgLN3`, `OrgFbm3`) to textures but left these
2D calls as maths noise.

## 2. Options

Estimates are for a cliff-filling near view on the desktop, after
rock-noise-tex. Look risk: none / small / visible.

1. **Cheap parallax height** (rule 12 style). The parallax steps only need
   a height. Give `TmRockRelief` a height-only mode (bed profile and plate
   steps, no joints, no gradient, no colour terms) for steps 0..2 and run
   the full relief once at the final `q`. Saves about 2.5 of the 4 relief
   evaluations: **~0.6-1.0 ms**. Look risk: small (joint edges no longer
   shift with parallax; the bed steps still do).
2. **2D noise from the rock-noise-tex textures.** Add an `NtNoise2` path
   for the `OrgNoise2` calls in `TmRockRelief`, `TmWallBeds` and the seep
   branch (one sample with gradients instead of ~40 ALU). Same textures,
   no new memory. **~0.4-0.8 ms** (more if option 1 is not done). Look
   risk: small; the pattern changes as it did for rock-noise-tex.
3. **Screen-size gates for wall terms.** `TmWallBeds` runs for any
   `wall > 0` and `TmWallDetail` gates only on `OrgFade(0.25, fp)`. Gate both
   calls on the shared octave fade of their finest term so mid-distance
   cliff pixels skip them, and lower the parallax iteration count by screen
   size (`pk` already fades parallax off; fade 3 -> 1 iterations earlier).
   **~0.2-0.5 ms** on mid-distance cliffs, little on a face at arm's length.
   Look risk: small, may remove distant bed shimmer.
4. **Cliff atlas in the surface cache.** Per-tile unique-UV charts built by
   the mesher for meshed-in cliff tiles, filled by the same SurfaceCache
   bake pass and texel budget; the frame reads albedo, normal and height and
   does one parallax step. Removes nearly all cliff work: **~1.5-2.5 ms**
   on cliff views, and lets cliff tiles drop to the cache-only variant
   (lower registers). Cost: chart generation in the mesh job (already the
   costly CPU path, see section 4), atlas memory (about 20-60 MB per tier
   for the near ring's cliff tiles), refresh churn when walking along a
   face, and seams between charts. Look risk: small if texel density
   follows the cache rings. Large effort; only after the surface cache ships.
5. **Biplanar instead of triplanar: does not apply.** Cliffs use no
   projected textures; rock is world-space 3D noise. With rock-noise-tex a 3D
   noise call is already 2 texture slices; biplanar would need 4. A
   face-aligned single 2D plane for wall-only octaves would save a sample per
   call but adds seams on bends; not worth it before option 2.
6. **Overdraw in canyons.** Depth priming (b/near-shader) already removes
   the hidden-wall cost; nothing cliff-specific to add.

## 3. Recommended order

1. Options 1 and 3 together, one small lane after both shader lanes merge;
   measure with the cliff poses (before/after, 1 seed).
2. Option 2, reusing the rock-noise-tex textures.
3. Surface cache as designed (cliffs fall back to live evaluation, now
   cheaper).
4. Option 4 only if the pose run shows cliffs still dominate after 1-3.

## 4. CPU side (related, RES-22)

Cliff chunks cost 8-12x a plain chunk in terrain jobs. Short look:

- Edited chunks leave the heightfield fast path for SurfaceNets
  (`src/Stabby.World/SurfaceNets.cs`). `NodeSpans` sizes each column's node
  span from the edits in its cell, so a sheer face gives one node per metre
  of face height per column (tens of nodes instead of about one), and each
  node runs `Features.EditColumn` over every edit near the cell.
- `Vertices` and `Quads` scale with surface area, and a wall adds area the
  heightfield view of the same chunk does not have.
- The vertex `Cover()` pass in `unity/Assets/Game/Terrain.cs` loops over
  every chunk edit per vertex.

Ideas for a CPU card: clip column spans to the face's horizontal footprint
per cell (not the edit's bounds), sort or bin edits per row once for
`Cover()` as `EditRow` already does for nodes, and use a coarser vertical
step for far rings where the lattice already doubles.
