# Rock mass and cliff-forming erosion

Status: design for Zach's review (12-09). Generation only; no runtime cost.

## Why cliffs read as inserts today

- Erosion runs 92 steps at 512 (about 45 m cells), then 8 steps at 2048 (about 11 m). The coarse result is bilinearly upsampled, so any wall it made is smeared over 45 m and becomes a slope.
- Hardness varies only with height (strata by world height, regional offset, plateau caprock, summit cores). Nothing is hard in one place and soft beside it.
- The slope cap tops out near 3.6 (about 75 degrees) on the hardest rock. Without undermining there is no scarp retreat, so rivers cut V-valleys and never canyons.
- Cliffs.Faces then finds a thin steep strip on a slope and places a 10 m face on it.

## Stages

Order: sketch -> **rock mass** -> erosion (changed) -> lakes, mesas, glacial -> climate, hydrology -> **faces from hard breaks** -> **process-sited features**.

### 1. Rock mass (new, after the sketch)

A sparse list of rock bodies, each with a shape, a vertical range and a rock kind from the material library. Kinds:

| Body | Shape | Landform it makes |
|---|---|---|
| Intrusion (granite) | blob, all heights | domes, inselbergs, tors, towers |
| Dike / resistant bed | long thin band, vertical | hogback ridges, fins |
| Sheets (limestone, sandstone, basalt flows) | one rule for every deposit: a main stack of beds and a sparser crossing stack, each with its own tilt. Every bed may be missing, and draws its own thickness, centre and hardness; grain varies all three along the bed, so beds pinch out, merge, split and leave lenses and gaps. A soft band lies under each bed, and between beds the country rock shows, so a deposit has no outline of its own. Beds bend with a damped share of the uplift and fold frame | stepped canyon walls, scarps, ledges and overhangs |
| Soft basin (shale, mudstone) | region | broad valleys, badlands |

Placement follows the sketch: mountains get intrusions and tilted beds, every landmass, arid upland and cliff shore gets limestone or sandstone sheets, hotspots get basalt flows. Each kind uses its own named stream.

Every kind shares one noise path: a domain warp bends all outlines, and a few stored grain fields, mixed with fresh weights per body and height step, ragged the outline, thickness, height and hardness and open gaps.

The list can be evaluated at any point and stores only shapes, so it is a few kilobytes and can ship with the map. One function, `RockMass.Hardness(x, y, h)`, becomes the single owner of hardness. Strata keep their banding and colour but take hardness from it. The global plateau caprock becomes regional caprock sheets.

### 2. Erosion that holds cliffs

- **Hard rock fails in blocks.** `Blocks` divides the rock into fixed, uneven joint blocks from its own stream, in world metres, so the 512 and 2048 grids share the same joints. Block size and direction vary by rock and place, mostly tens of metres up to 100-200 m; beds give block tops and bottoms. Every cell of a block shares one hardness and wears down as one piece, never below the drain floor of its rivers, so wear cannot shred a block into one-cell roughness. A block stands until soft rock under it has retreated, a river or waves cut its foot, it is taller than it can hold, or too few of its sides still have neighbours to lean on. Then it falls whole, down to the next bed, and leaves a broken face and a ledge. `BlockFailure` owns this rule.
- **Soft rock keeps its slopes.** The slope cap and diffusion act on soft rock and loose debris only. Soft beds under hard ones also retreat by weathering, so faces between gullies undercut too.
- **Debris.** A fall lands as an uneven pile, recorded in `Sediment`. Rivers and waves carry off what they reach; river sediment that meets a pool fills it before moving on, which gives flat valley floors. Falls from the full-grid steps that still show are stored with the map (cell, volume, rock, direction, age) for later boulders; `BoulderShare` reserves their volume and is 0 until that card.
- **Outlets stay open.** Lowering blocks whole, dropping debris and diffusing soil can all leave a dam across a channel that was open before. `Erosion.Breach` cuts such a dam back to the channel and passes the volume downstream. Pools that the land held before are kept.
- **Loss on divides.** A divide gathers no water, so between block falls rivers take nothing from it. Three things lower it. A block's exposed part is judged against its neighbours after they have fallen, by the width of the part that stands clear. Half-length steps keep uplift per step small. And `ExposureLoss` weathers every rock by how much of its side area is open to the air, looked up in eight directions at 12, 30 and 60 m: a flat cap or the middle of a wall loses almost nothing, a fin or a lone column loses a lot. The rate grows with softness (`Erodible`), rain and frost, and the waste goes to the sediment budget. It is a loss rate, not a height limit, and it moves nothing between neighbours, so cliff edges stay sharp. Wind was tried as an extra on the windward side in dry climates and showed nothing at this scale.
- **Fine steps.** Large blocks fail in the coarse steps; only the last 6 of 200 half-length steps (50,000 years each) run on the full grid. More fine steps bring back one-cell gullies in hard rock.
- **Gully floors and mouths.** A notch one cell wide would read as a slit, so its lower bank is cut back and the floor is never raised. A wall one cell thick between the sea and low ground is breached by waves.
- **Canyons.** Canyon walls step only where beds contrast. Strata hardness is spread wide enough (`StrataContrast`), and each bed cycle varies, that hard beds reach the standing hardness and soft ones do not; before, nearly all canyon rock was soft enough to be trimmed to a smooth slope.
- **Smooth upsampling.** The coarse erosion change is upsampled with a spline, and the fine block steps put the edges back. The earlier edge-weighted upsample copied 45 m cells into visible speckle.
- **Resolution fallback.** If edge-aware upsampling isn't enough, add a 1024 stage (for example 60 steps at 512, 30 at 1024, 12 at 2048). That is about 1.7 times today's erosion cost.
- Block falls run in a fixed order, so the result stays deterministic under Parallel.

### River edges and beds

- A river crossing a hard body cuts slower than the soft rock around it, so it narrows into a gorge or rapids with hard bank cliffs a few metres high. Soft reaches widen into valleys and floodplains.
- Bed material comes from two values erosion already has: bed hardness and stream power (flow times gradient). Steep reaches over hard rock get bedrock and boulders, middling reaches get gravel and cobble, and slow reaches over soft rock get mud and silt. The beds draw on the ground-list materials, so there is one material path.

### 3. Faces from hard breaks

Cliffs.Faces sites faces where a hard body's edge meets a height jump. A face spans from the top of the hard layer to the talus contact, so it covers the full scarp height. The slope-threshold siting is removed. The face side-edge rules (19adb2e1) stay. Exposed stone is then mostly hard rock coloured by its kind; exposed soft rock gets soil, scree or gravel from the ground lists.

### 4. Process-sited features

These are candidate fields derived from rock mass plus erosion. Features go where the score is high:

- **Undercut** (soft under hard at a scarp foot): alcoves, overhangs, shelter caves. Erosion records how far the soft bed has retreated under each block still standing; `Overhangs` carves one long recess per site along that bed, joins neighbouring segments that run nearly straight into one edit, and needs a roof of hard rock over its whole length.
- **Fin** (thin hard body eroded on both sides): arches, windows.
- **Remnant** (a rock edge that has retreated): `RockRemnants` leaves hoodoos and buttes where a hard bed caps a soft one, and tors where the rock is massive and jointed. One form serves all three: joint sets give the plan, and each bed is worn back by its hardness along the dip of the wall behind. Tops stay at or below the edge they were cut from; `WorldChecks.CheckRemnants` holds the rules. An edge without the right beds gets nothing.

## Provinces, materials and biome

- **Provinces.** Sketch regions become provinces. Each carries a rock suite (which bodies get placed there), a climate bias (a rainfall and temperature nudge) and the biome it should become.
- **Order.** Provinces, then rock bodies, then erosion (hardness, rainfall, temperature, and a small wind term), then climate from the land with the province bias, then biome from climate plus rock with a province pull. Nothing feeds back to an earlier stage.
- **Borders follow the land.** The province pull is one tuning value. The target is "mostly as drawn, with believable exceptions": a lake in a desert province greens its shore, and a high peak gets scrub or snow.
- **Rock kind sets materials.** The bare-stone colour, plus the soil and debris it weathers to: granite to grit, sandstone to sand, basalt to dark clay, shale to grey mud and flaky scree, limestone to thin pale soil. Biome adds coats on upward faces.
- **Relief is rock kind times climate.** Joint pattern from the rock kind; frost-shattered, rounded or wind-scoured from the climate.
- **Sister biomes.** Biomes that share a climate split by ground (sand supply, rocky ranges), and every feature checks its own conditions, so nothing bleeds across a border.

## Cards (in order)

1. **Rock mass stage**: bodies, the `Hardness` owner, a debug map. No erosion change yet. Small. Opus.
2. **Erosion**: slope cap by hardness, collapse with talus deposition, edge-aware upsampling. Large; this is where the look comes from. Opus. Shots for Zach.
3. **Resolution stage**: only if card 2's shots show smeared walls.
4. **Faces from hard breaks**: replaces slope siting.
5. **Process-sited features**: re-sites arches and totems.

Ground materials (b/ground-lists) merge first, so exposed stone, scree and soil look right while these are tuned.

## What changes or goes away

- The tableland flattening after erosion is gone: plateau uplands keep the relief erosion gives them.
- The global caprock (PlateauHeight) is folded into caprock sheets.
- Mesas.Raise should come out of erosion over caprock. It stays until card 2 shows erosion makes mesas, then it inherits that path.
- The b/debris-aprons post-pass is replaced by collapse deposits and won't be merged. Its bare-mask idea (keep faces and cave mouths clear) carries over.
- Many terrain-statistic tests will need re-pinning. Every card bumps GeneratorVersion.

## Budget

Bake time only. Target: card 2 adds at most 25% to terrain-stage bake time. The fallback resolution stage would roughly double erosion time. Map size grows by a few KB for the body list and nothing per vertex. Load time is unchanged.
