# Plate uplift and 3D geology

Status: design for Zach's review (12-10). Generation only. Load time and map size do not change.

## Why

- Today mountains come from drawn range polylines and highland discs in `Sketch.BuildUplift`, so ranges look placed rather than grown.
- Rock is a set of 2D bodies (`RockMass` intrusions, dikes, caprock, tilted beds, basins) that are the same at every depth. Summit cores are hard wherever they are drawn, whether or not erosion has cut down to them.
- Relief balance (b/relief-balance, parked) added an uplift ceiling and then lifted summit cores back above it. The two adjustments cancel each other out and give narrow spikes.
- In the n=1 stream-power model, relief is set by uplift rate over erodibility (U/K). The 12-10 sweep confirmed it: halving uplift or doubling erodibility gives the same terrain. A ceiling is not needed.

## Model

### (a) Plates make the uplift field

- A few crust plates (5-7 at 23 km). Each has a seed point and a motion vector, from streams `plate-seeds` and `plate-motion`. Motion leans slightly toward the map centre so most maps get at least one collision through land.
- Boundaries are the warped Voronoi bisectors between plates (`plate-warp`). Each point finds its two nearest plates, its distance to their boundary and its position along that boundary.
- Convergent boundaries (plates closing) raise a belt. Belt height scales with the closing speed. Width and strength vary along the belt (`plate-belts`), so a range has passes, high massifs and tapering ends.
- Divergent boundaries (plates opening) lower a rift axis and raise its shoulders slightly.
- Hotspots (`plate-hotspots`) are fixed mantle points. The plate above carries older bumps away along its motion, so each track is a chain of shrinking domes.
- Everything else gets low background uplift with fractal noise.
- The land mask, corridors, lakes, cliff shores and coast taper still apply on top, as they do now. Plateau highlands stay until a later card derives them.

### (b) Terrain grows with erosion

- The starting surface is near sea level: uplift × `PlateStartRelief` (30 m) plus small noise, instead of uplift × 700 m.
- Uplift and stream-power erosion run together over the existing 100 steps, the coarse-then-fine schedule. This is the approach of Cordonnier et al. 2016, "Large scale terrain generation from tectonic uplift and fluvial erosion" (Eurographics). Channels take the place of the belt's drainage divides, not ours.
- `PlateUpliftRate` and `Erodibility` set the relief level. There is no ceiling, no core lift and no per-peak exception.
- Equilibrium is reached in about 5-10 steps, so the result depends on U/K, not on the step count.

### (c) Geology is a 3D field

- Hardness is lithology at (x, y, z) in rock coordinates. Here z_rock = height − cumulative uplift so far, so rock rises with the crust and the surface cuts down through it.
- **Layers:** the existing strata sequence, read at z_rock plus a fold offset.
  - The fold is a smooth wave across the boundary, with amplitude scaled by how hard the plates squeeze (`FoldAmplitudeM`, `FoldWavelength`).
  - Thrust steps (`ThrustThrowM` every `ThrustSpacing`) offset the layers in belts.
  - The result is strike ridges and hogbacks that run parallel to ranges.
- **Plutons:** buried bodies whose tops sit at a depth that varies (about 2-6 km, shallower in belts, stream `geology-pluton`). They become hard only where the cut depth (cumulative uplift − height) passes their top. Because cut depth is largest in belt cores, granite massifs appear there by process rather than by drawing.
- `RockMass.Hardness(i, h)` stays the one owner of hardness. When the switch is on it reads lithology. The 2D intrusion bodies are skipped, and the other bodies stay until later cards replace them.
- The material library's strata colour must read the same z_rock (regional offset = library offset + fold − uplift), or colour bands drift off the hardness ledges. This is card 3.

### (d) Provinces come from plates

- Belt cores become mountain provinces: alpine, scree and pluton outcrops.
- Belt flanks become foothills and forelands: folded strata, hogbacks.
- Rifts become basins: soft fill, lakes and wetlands. Hotspot tracks become volcanic provinces.
- Province labels replace drawn `Regions` for biome hints, landmarks and settlement district preferences.

## What it replaces

| Today | After |
|---|---|
| `Sketch.BuildUplift` range polylines and summit highland discs | plate sample |
| `RockMass` intrusion bodies (range stocks, mountain-region stocks, summit cores) | buried plutons in 3D geology |
| `RockMass` tilted beds, dikes, soft basins | folded and faulted layers, rift fill (later cards) |
| relief-balance uplift ceiling and core lift | nothing: U/K sets relief |
| drawn mountain `Regions` | plate provinces |

## Stage order

1. Land mask, then plates. Plates are a new sketch step and depend only on the seed.
2. Uplift field from plates, with land, corridor, lake, cliff and coast factors.
3. Geology field: per cell lift, fold offset and pluton top. Cheap 2D arrays, evaluated once per grid.
4. Initial height near sea level.
5. Erosion steps: coarse, then fine. Each step sets `RockMass.Years` so z_rock follows cumulative uplift.
6. Tableland, lakes, mesas, volcanoes, glacial, climate, hydrology: unchanged.
7. Provinces, biomes, features.

## Determinism

- Plates, belts, hotspots and geology use their own named streams. They add streams and never draw from existing ones.
- Plates are rebuilt from the seed wherever a `RockMass` is built (erosion, checks, render), so no plate state is stored or shipped.
- All loops are per-cell `Parallel.For` writes, and erosion stays in drainage-stack order as now. The result is bit-identical on the same runtime.
- No trig: directions are normalised random vectors, and folds use a smoothstep triangle wave.

## Bake-time budget

- Plates: about 7 seeds plus ≤ 1 hotspot × 5 points per sample, for n² samples twice (sketch and rock). At 512 that is 0.5 M samples, about 30 ms. At 2048 it is 8 M, about 0.4 s across cores.
- Hardness gains one multiply-add and one smoothstep per call. Erosion time is unchanged within noise (prototype: 2.2-2.4 s at 512 for both paths; 2048 bakes generate in 8.1-10.5 s against 8.5-9.8 s).
- Target: ≤ +5% total bake at 2048. Nothing is stored per vertex and nothing is added to the map file.

## Risks

- Belts can miss land on some seeds, giving flat islands. This is acceptable (features need not appear on every seed). The inward motion bias keeps it rare.
- Hard pluton or fold bands reach Hold = 1 and lift the slope cap to about 10. Cliffs then become too common: with pluton hardness 0.6 the prototype had 20-26% of land steeper than 54°. Pluton hardness 0.3 brings it to about 9%. Fold amplitude barely matters.
- Strata colour will not match hardness ledges until card 3.
- Sweep and terrain-statistic tests will move. Re-pins happen in the card that turns the switch on, not before.
- Hall, mine and cave sites that need tall cliffs (HallsBuildAtFullSize) depend on where belts fall.

## Prototype results (512, seeds 3 / 4)

| | old | plates (rate 1.0e-3, pluton 0.3) |
|---|---|---|
| peak | 1915 / 1919 m | 898 / 1213 m |
| top summit clearance | 682 / 681 m | 393 / 153 m |
| land > 35° | 21.5 / 22.1% | 27.7 / 22.4% |
| land > 54° | 10.6 / 8.9% | 9.1 / 8.6% |
| generate | 2.3 / 2.4 s | 2.4 / 2.2 s |

- Rate 1.2e-3 reaches 1.2 / 1.4 km but 36 / 27% of land passes 35°. In stream power, peak height and slope both scale with U/K, so a higher rate alone cannot give tall ranges with gentle flanks. Card 2 needs longer drainage across belts (wider land, lower K on flanks, or diffusion on hillslopes) rather than a bigger rate.
- Wider belts (0.15) made more land steep, not less.
- Shots (2048, seeds 3 and 4): the single horn above each range is gone. Belts read as long, even ridgelines with forested lowland in front, but flanks are still fluted badland walls, and seed 3 keeps a blocky massif where a plateau shoulder survives.
- New violations with the switch on: seed 3 has one cliff crossing a road at 512 and a 6 m near-field jump at 2048. Card 2 fixes them before switching on.

## Card 2 results (hillslope diffusion)

With the switch on, `Erosion.Diffuse` runs extra passes so linear diffusion scales by `PlateDiffusion` (20). The pass count comes from the capped per-pass rate, so it is the same at 512 and 2048. Rate still scales by softness, so hard rock keeps its edges.

| 512, seeds 3 / 4 | old | card 1 | card 2 |
|---|---|---|---|
| peak | 1915 / 1919 m | 898 / 1213 m | 1154 / 1381 m |
| top summit clearance | 682 / 681 m | 393 / 153 m | 424 / 151 m |
| land > 35° | 21.5 / 22.1% | 27.7 / 22.4% | 19.6 / 15.8% |
| land > 54° | 10.6 / 8.9% | 9.1 / 8.6% | 2.2 / 2.5% |
| generate | 2.5 / 2.1 s | 2.4 / 2.2 s | 2.4 / 2.5 s |

- Diffusion ×4 and ×10 move the numbers part of the way. With ×20 both seeds reach the peak target and land below today's steep share.
- Soft cover over the belts (lower hardness near the lithology top) changed nothing measurable, alone or with diffusion, so it was removed.
- Both card-1 failures are gone: seed 3 has no cliff crossing a road at 512 and no near-field jump at 2048.
- At 2048 (generate 9.4 / 8.6 s vs 8.5 / 8.4 s old; maps 41 / 42 MB vs 48 / 44 MB old, read back in about 0.1 s), new violations remain. Seed 3: alpine has one variant on 80% of its cells, and one mesa measures 202 m against a sketched 302 m. Seed 4: one ground pad is 0.13 m off level. The seed 4 town-wall failure comes from main.
  - Alpine variant: heath scores low slope and scree scores steep, high ground (content/biomes.json). Lower, gentler alpine lets heath win. This is a content tuning question for card 2's switch-on, not a code defect.
  - Mesa width: the cap is intact, a flat top with a cliff on every side, about 200 m across. The sketched width (2 × `Mesas.Extent`) adds the full outline-noise allowance, and this mesa's noise pulls its outline in. It misses the tolerance by 2 m (100 m off, 98 m allowed). The new terrain only moved where the mesa sits.
  - Pad off level: the same class as the seed 107 toll plot and the seed 5 roadmap item. A house plot meets another edit, so the walked surface is not flat.
- Shots: foothills now read as slopes with forested lowland in front. Seed 4 flanks are still fluted, but less so.

## Relief card (GV 357, seed 3)

Card 2's x20 diffusion rounded mountains into clay. Mountain (h > 300 m) |laplacian| p90 at 512 is 0.49 at x20 and 2.23 at x1. The hardest strata band is 0.46, so Hold peaked at 0.37, under `TalusHold`. Plate worlds therefore had no rock-held faces and almost no talus. A per-pass rate of 0.24 also left one-cell modes almost undamped (factor -0.92).

Changes: `PlateDiffusion` 20 -> 6, `HoldHardness` 0.75 -> 0.5 (limestone and basalt bands hold faces; strata contrast stays, so cave rock is unchanged), `MaxDiffuseRate` 0.24 -> 0.125 (more passes, so the same diffusion damps checkerboards). At 2048, sharp-foot cells (a 28-42 degree apron next to a face over 60 degrees) go from 432 to 6730 and the peak stays near 1.4 km. Raising `StrataContrast` to 0.8 instead gave 9432 but moved caves off their pinned seeds. A Hold-gated diffusion variant made broken faces but failed the rill check.

## Cards in order

1. **Prototype** (this branch): `WorldConfig.PlateUplift` switch, off by default. Includes plates, co-evolving erosion from near sea level, 3D lithology in `RockMass.Hardness`, and intrusions skipped. CLI `--plates 1`. No GV bump while off.
2. **Tune and switch on:** pick `PlateUpliftRate` and hardness for target peaks (about 1.1-1.4 km), steep-land share (about 15-20%) and summit clearance. Bump GV, re-pin terrain-statistic tests and say which.
3. **Strata colour in rock frame:** the material library offset reads lift and fold. Cliff faces line up with hard layers.
4. **Retire 2D bodies:** dikes, tilted beds and basins become layer and fault features, and rifts get soft fill. Delete the range polylines and summit discs from the sketch and the sketch file format.
5. **Provinces from plates:** biome hints, landmarks, settlement styles and district preferences.
6. **Hotspot volcanoes:** `Volcanoes` and `SketchHotspots` read the plate hotspot tracks instead of their own placement.
