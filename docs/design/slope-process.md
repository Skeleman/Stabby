# Slope process: rock faces, debris slopes and channels

Status: phase 1 diagnosis for review (12-20). Generation only; no runtime cost.
Measured on main c431c89f (GeneratorVersion 450) with a throwaway probe (not in the repo).

## What Zach saw (playtest 12-20, seed 3 at 2048)

Mountains read as layer cakes, no gullies show, cliff walls are smooth and either
vertical or flat, there are no debris or soil slopes below rock, and shores are steps.

## How it was measured

- Mountain terrain: dry land at least 100 m high with at least 300 m of relief in a
  1 km window. Seed 3 at 2048 has 64 km2 of it (12% of the map); seed 3 at 512 has 51 km2.
- Slopes on the erosion grid (central differences), on a 45 m subsample, and on the
  played surface (`TerrainDetail.Sample`, 1 m step) at 300k random points.
- Firm rock: `RockMass.Hold(hardness at the surface) >= StandHold`, the rule that
  decides whether erosion lets a cell stand.
- Channels: cross-contour curvature `d = mean(h(p +- W t)) - h(p)` on flanks over 15
  degrees; a channel where `d > 0.1 W`, a ridge where `d < -0.1 W`.
- Steps: 40 m downslope profiles cut into 4 m runs; a profile is stepped when it has
  both a flat run (under 12 degrees) and a wall run (over 55 degrees).

## Findings

### 1. Mountains are too steep, not bimodal at the grid, and stepped at the surface

Share of mountain area by slope (degrees):

| Source | 0-10 | 10-25 | 25-40 | 40-60 | 60-90 |
|---|---|---|---|---|---|
| 2048 grid 11 m, all | 10.7 | 18.9 | 20.9 | 24.8 | 24.8 |
| 2048 grid, firm rock (55% of area) | 11.3 | 18.4 | 17.6 | 21.8 | 30.9 |
| 2048 grid, soft rock | 9.9 | 19.4 | 25.0 | 28.4 | 17.3 |
| 2048 grid, 45 m subsample | 6.8 | 19.4 | 24.1 | 29.7 | 19.9 |
| 2048 played surface, 1 m | 13.1 | 23.5 | 16.1 | 18.7 | 28.6 |
| 512 grid 45 m, all | 9.2 | 18.6 | 20.2 | 24.6 | 27.4 |
| 512 played surface, 1 m | 9.5 | 22.2 | 18.0 | 19.6 | 30.6 |
| Real ranges (rough target) | 5-15 | 15-25 | 40-55 | 10-20 | 3-10 |

- Half the mountain area is steeper than 40 degrees and a quarter is steeper than 60.
  The 25-40 band, where talus, colluvium and soil-mantled slopes sit, is the smallest
  band on the played surface (16%).
- At the grid the 5-degree histogram is almost flat from 5 to 75 degrees: there is no
  angle of repose peak. The played surface is bimodal (peaks at 15-25 and 65-80), so
  the layer cake is finished by the near field.
- Stepped 40 m downslope profiles: 21% on the grid, 42% on the played surface. The
  near field doubles the flat-and-wall pattern.
- Soft rock still has 17% of its area over 60 degrees: these cells sit under or beside
  firm caps, so their slope is set by the firm wall next to them.

Slope maps of the steepest 4 km window (green 0-10, yellow 10-25, orange 25-40, red
40-60, purple 60-90) show flat green benches ringed by thin purple walls on the grid,
and fine orange and red contour stripes added on every slope by the near field.

### 2. Firm rock has no hillslope process; it only fails in flat-topped blocks

- 55% of mountain area at 2048 (63% at 512) is firm rock. Erosion's diffusion runs at
  `k * max(0, 1 - Hold / StandHold)`, so it is exactly zero on firm rock; the slope cap
  (`SoftTop`) also skips firm rock. Firm rock changes shape only by stream incision,
  `ExposureLoss` and `BlockFailure`.
- `BlockFailure.Try` lowers every cell of a failing block to one `ledge` height, snaps
  it to the top of the nearest firm bed (`LedgeSnapM` 100 m scan, then `Seat`), and
  leaves the uphill neighbour standing. Each fall therefore makes one flat tread and
  one vertical riser. This is the source of "exactly vertical or exactly horizontal".
- Beds are level bands (59 m content cycle; partings every 12 m). Where squeeze is zero
  nothing dips, so treads line up across a whole range and read as layer-cake rings.
  The firm map shows firm/soft contacts following contour lines.
- Block and cell edges run on the grid. Walls follow the D8 flow and block outlines,
  so long walls run in straight axis or 45 degree segments with one-cell stairs.
- `NearField.Ledge` adds up to 4.5 m steps at parting heights on every crag face, and
  `Crag` adds vertical relief: that doubles the stepped share (21% to 42%).
- Joints are not the bias: face directions are spread evenly against both joint sets
  (each 10 degree bin 20-24% out to 40 degrees, for faces and for 25-40 slopes alike).
- Flats over firm beds: 60% of flat mountain cells have firm rock 2 m down, against
  55% of all mountain cells, so benches favour firm tops only mildly; the treads come
  from the block cut more than from bed exposure.

### 3. Debris does not stay on slopes

| Grid slope | No loose cover | 0.4-2 m | over 2 m | Material bare (soil under 0.15 m) |
|---|---|---|---|---|
| 0-10 | 12% | 57% | 28% | 1% |
| 10-25 | 26% | 54% | 14% | 1% |
| 25-40 | 34% | 46% | 13% | 79% |
| 40-60 | 43% | 37% | 15% | 100% |
| 60-90 | 59% | 30% | 8% | 100% |

- Fallen rock: `DebrisShare` 0.5 of each fall becomes at most five cone lumps; the
  rest, all `ExposureLoss` weathering and all soft-rock trim go into river flux and
  leave the slope. On seed 3 at 2048 the 1210 recorded mountain falls piled 11.6 Mm3,
  an average of 0.18 m over the mountains.
- Lumps are skipped where flow is channelled and are capped at `PileRepose` 0.75 of
  their radius, so no apron grows continuously along a wall foot.
- Below 153k cliff cells (over 55 degrees) the first four cells downhill are 25-40
  degrees only 29% of the time; 32% are still over 40 and 38% are under 25. Loose
  depth there has a median of 0.5 m. There is no talus apron at the angle of repose.
- There is no regolith production on rock and no slope-dependent transport of loose
  material, so loose cover is a deposit of rivers and lumps, not a mantle.
- The material does not read erosion's loose cover at all. `GeoFields.SoilM` is a
  formula (`MaxSoilM * min(1, weather * steep + 0.6 * flood)` with
  `steep = 1 - smoothstep(0.15, 0.7, tan)`), so every slope over 35 degrees is bare rock
  even where erosion left metres of debris, and every gentle slope is soil even over a
  freshly fallen block. That removes the rock/debris contrast Zach asked for.

### 4. Channels exist at 50-200 m but not at 10-25 m, and they are slots

| Width W | Grid channel% | Played channel% | Grid ridge% | Mean channel depth |
|---|---|---|---|---|
| 10 m | 23.6 | 30.4 | 29.3 | 6 m |
| 25 m | 29.0 | 30.8 | 39.9 | 15 m |
| 50 m | 31.8 | 32.1 | 45.1 | 30 m |
| 100 m | 32.2 | 32.3 | 46.8 | 54 m |
| 200 m | 30.7 | 30.8 | 47.9 | 88 m |

- Drainage density on mountains (seed 3 at 2048): 3.1 km/km2 for 2 ha catchments, 1.7
  for 5 ha, 0.6 for 20 ha. Incision at 100 m half-width: median 56 m for 2 ha, 71 m for
  5 ha. Rivers do cut, and deeply.
- The channel share is flat with scale: no scale has more channels than another, and
  ridges outnumber channels at every scale. Real flanks show dense fine drainage
  (10-50 m spacing) that fades into larger valleys.
- Why fine channels are missing: 194 of 200 steps run on 45 m cells and are spline
  upsampled; only 6 steps run at 11 m. On firm rock (55%) side walls of an incised
  channel have no slope cap and no diffusion, so a channel is a vertical slot along a
  D8 path, not a V; slots read as walls, not gullies, and follow grid directions.
  `SmoothRills` then cuts one-cell crests and banks. The near field adds only noise
  concavity at 10 m (24% to 30%), not channels that follow flow.
- The mesher is not the loss: the played surface carries the grid channels unchanged
  at 25-200 m.

### 5. Beaches (for the follow-up card)

- Shores take the same firm-block rules as mountains: block falls leave a flat tread
  and a riser, and wave planation (`BlockFailure.Wave`, `BeachGrade` 0.015) only
  lowers a platform. I found no process that moves sand along or onto the shore in
  the code read for this card (to confirm on the beach card), and the material again
  comes from the slope formula, not from deposits.
- The seed 3 bake already warns: 30% of 11,398 coast cells are low beach, the beach
  seabed sits on the -1 m terrace at 3,450 of 16,997 near-shore cells, and it ripples
  along grid lines at 1,175 of 14,982.
- A beach needs a sediment supply (river mouths and cliff falls), wave transport that
  builds a shore profile at a grade set by grain size, and the material reading that
  deposit. It should reuse the regolith field below.

## Root causes, ranked

1. **Firm rock has no hillslope transport.** Diffusion and the slope cap stop at
   `StandHold`, so half of every mountain changes only by vertical block cuts and
   slot incision. This is the main cause of the 47% over 40 degrees and the missing
   25-40 band.
2. **Block failure cuts to flat, bed-snapped treads.** One height per block, snapped
   to a firm bed top, makes the vertical/horizontal bias and the stairs.
3. **Debris leaves the slope and the material ignores it.** Half of every fall, all
   weathering and all soft trim go to rivers; `GeoFields.SoilM` is a slope formula, so
   rock vs debris is set by angle, not by process.
4. **Level beds and near-field ledges.** Level strata line up the treads; `Ledge`
   and `Crag` add stepped stripes at the surface (stepped share 21% to 42%).
5. **Fine channels have no process at 11 m.** Six fine steps, no side-slope failure
   on firm rock, and noise in the near field.
6. **Grid-direction walls.** D8 paths and block outlines on the cell grid.

## Plan (phase 2, in order of impact)

Each step bumps GeneratorVersion and re-pins. Bake cost is for seed 3 at 2048, where
erosion takes 24-27 s and the whole terrain stage about 30 s today.

### A. Regolith field and nonlinear hillslope transport (causes 1 and 3)

- `Sediment` gains a regolith thickness that every process feeds: weathering on rock
  converts rock to regolith at a rate that falls with thickness (a soil production
  function, `P0 * exp(-depth / h0)` with rate by hardness), block falls drop their
  whole volume as regolith, and soft trim becomes regolith instead of flux.
- Regolith moves downslope by nonlinear creep, `q = K S / (1 - (S / Sc)^2)`, with the
  critical slope `Sc` from the grain (about 0.7-0.8, 35-38 degrees). It runs on all
  cells, firm or not, but moves only regolith. Bare rock above `Sc` sheds what it
  makes; slopes below fill to the angle of repose and form aprons, cones and
  colluvium on their own.
- Rivers take regolith where it reaches a channel (the existing flux path).
- Material: `GeoFields.SoilM` is replaced by the regolith depth (soil where fine and
  weathered, scree where fresh and coarse). Bare rock is where regolith is thin.
- Retires: the `steep` term in `GeoFields.SoilM`, `Pile` lumps and `PileRepose`,
  `TalusChannelM3`, the post-hoc talus in the near field (`OutcropScree`), and the
  soft-rock trim to flux.
- Cost: one implicit or a few explicit sweeps per step over land; about +3-6 s at
  2048 (the existing diffusion pass costs about that).

### B. Block failure along tilted planes, not to flat treads (cause 2)

- A failing block breaks along a plane through its foot at a draw from the rock's
  joint and bed dips (steep for joints, bed dip for slabs), not to one height. The
  plane, not a snapped bed top, sets each cell's new height, so walls lean and treads
  slope. Already on the ROADMAP as "flat tilted failure planes".
- Firm rock also gets a slow threshold failure: cells steeper than the rock's
  standing slope lose their overhang to regolith a little each step, so walls retreat
  and round off instead of standing for ever.
- Retires: `LedgeSnapM`, the `Seat` snap, `LedgeLo/LedgeHi`.
- Cost: small (block work is already done; the plane is a per-cell evaluation).

### C. Dipping and deformed beds everywhere (cause 4)

- Every region's beds get a dip and strike from its plate setting (gentle 2-10 degrees
  on cratons, steep in folded belts), plus long-wave warping, so treads cross contours
  and differ across a range. `RockMass.Lithology` already has the fold path; it needs
  a base dip where squeeze is zero.
- Remove `NearField.Ledge`: the steps it fakes come from the beds once beds dip and
  block failure follows them.
- Cost: none at bake beyond a few evaluations.

### D. Fine channels from flow (cause 5)

- Raise fine steps from 6 to about 20 at 11 m (Zach's "resolution fallback" path)
  once A gives side slopes a process; with creep active, incised channels widen into
  V shapes rather than slots. Expected cost: about +10-15 s at 2048 (each fine step is
  about 0.6 s).
- Near field: carve sub-cell channels from the grid's flow accumulation (flow lines
  between cells with a depth from stream power), replacing the noise gullies in
  `NearField` (lines 901-956) and the `SmoothRills` crest cut.
- Retires: Fine gully noise, `SmoothRills`.

### E. Multi-direction flow for walls (cause 6)

- Use a multi-direction or D-infinity split for flux on slopes before channels form,
  and smooth block outlines with the joint field, so walls stop following 45 degree
  steps. Cost: small.

### Expected result

After A and B the 25-40 band should hold the largest share of mountain area, faces
over 60 degrees fall to 5-10%, and every wall over 20 m has an apron below it at
30-38 degrees. These are measurements to watch, not tests; the probe numbers above
are the before state.

## Bake time

Before: seed 3 at 2048 erosion 24-27 s, terrain stage 30-33 s; seed 3 at 512 erosion 9 s.
Plan A-E together: estimated +15-25 s at 2048, inside the 60 s budget.

## Shots (seed 3 at 2048, main c431c89f)

- Distant mountain from the sea: level strata bands wrap every face, walls near
  vertical with flat treads, no gullies on the flanks, and the cliff meets the
  sea as a step with no beach apron.
- Cliff close: horizontal bed ledges, smooth faces with no channels or fall
  scars, and a flat shelf at the foot instead of a talus cone.
- Slope below a cliff: a bare smooth mound under a banded face, with no scree
  and no 30-38 degree apron.
