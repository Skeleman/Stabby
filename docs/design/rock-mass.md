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

- **Slope cap by hardness.** Hard rock may hold near-vertical slopes (cap around 10). Soft rock stays near 0.7-1.
- **Undermining and collapse.** When soft rock under a hard cell erodes past the cap, the hard edge fails. Its material is deposited downslope at the angle of repose. This gives scarp retreat and talus in one step, so debris aprons come from erosion itself instead of a later pass. The Aprons.cs post-pass is dropped.
- **Canyons.** In dry, uplifted caprock regions with low diffusion, rivers cut while the walls stay up, and alternating hard and soft beds give stepped walls. Wet regions still make valleys.
- **Edge-aware upsampling.** The coarse erosion change is upsampled with the full-resolution body edges as breaklines, so a wall stays a wall at 11 m. This is the key fix for "10 m faces on 80 m slopes", and it costs less than running more fine steps.
- **Resolution fallback.** If edge-aware upsampling isn't enough, add a 1024 stage (for example 60 steps at 512, 30 at 1024, 12 at 2048). That is about 1.7 times today's erosion cost.
- Collapse runs in drainage-stack order, so the result stays deterministic under Parallel.

### River edges and beds

- A river crossing a hard body cuts slower than the soft rock around it, so it narrows into a gorge or rapids with hard bank cliffs a few metres high. Soft reaches widen into valleys and floodplains.
- Bed material comes from two values erosion already has: bed hardness and stream power (flow times gradient). Steep reaches over hard rock get bedrock and boulders, middling reaches get gravel and cobble, and slow reaches over soft rock get mud and silt. The beds draw on the ground-list materials, so there is one material path.

### 3. Faces from hard breaks

Cliffs.Faces sites faces where a hard body's edge meets a height jump. A face spans from the top of the hard layer to the talus contact, so it covers the full scarp height. The slope-threshold siting is removed. The face side-edge rules (19adb2e1) stay. Exposed stone is then mostly hard rock coloured by its kind; exposed soft rock gets soil, scree or gravel from the ground lists.

### 4. Process-sited features

These are candidate fields derived from rock mass plus erosion. Features go where the score is high:

- **Undercut** (soft under hard at a scarp foot): alcoves, overhangs, shelter caves.
- **Fin** (thin hard body eroded on both sides): arches, windows.
- **Remnant** (a small caprock patch over soft rock): hoodoos, towers, buttes.
- **Exposed intrusion**: tors, boulder fields.

Existing landmark arches and totems are re-sited onto these scores. A site with no good score gets no arch.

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
