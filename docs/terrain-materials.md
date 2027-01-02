# Terrain materials: audit and target

Design note for the terrain pixel path (`TmEvaluate` in
`unity/Assets/Viewer/Shaders/TerrainMaterials.hlsl`, ground index in
`BiomeField.hlsl`). Numbers are 2160p GPU base ms on the dev desktop,
FrameBudget poses forest / river / near, seed 3 at 2048.

## 1. Audit: what runs today

Every terrain pixel runs the same front half, whatever it ends up being:

- Jitter noise `jn`, the water level, a strata sample and one jittered field
  coordinate (`TmCoatUV`), which every reader of a ground field shares.
- `TmGroundAt`: 4 index loads and 3-4 noise octaves.
- Coat-weight sharpening, `TmGrowth`, the `br` break noise, rock mix `m`.

The rest of the shared work runs only where it can change the pixel:

| Work | Runs where |
|---|---|
| border scores, height block and up to 4 ground reads in `TmGroundAt` | the 4 cells name more than one ground; otherwise that one ground is read once |
| 16 more loads for grounds whose borders roam | well above water, where one of the 4 cells has the wander flag |
| `TmGroundFar` | the ground has a far profile |
| border shapes (`TmShapes`, 2 tile reads) and whole stones (`TmGrains`) | two materials share the pixel: rock and cover, two grounds, sward and bare soil, or a road, crust or peat edge |
| pebble patches and broken ground (`OrgMacro`, `TmBrokenAt`) | a soil or rock shows |
| biome colour and `TmTone` | the ground leaves some coat visible (`gd.a` below 1) |
| `TmGroundPatch`, tone and grade | some ground shows (`m` below 1) |
| `TmFallLine` | ground shows and its profile, or the coat, has runs |
| worn and drift noise (`TmGrassPatch`) | the grass coat runs |
| scree band (`scr`) and its wall field | near, on a blend of rock and ground |
| sun shadow lookup and its jitter noise (`frag`) | inside the shadow distance |
| wind gust on far grass (`frag`) | near the end of the grass reach, where grass turns into ground colour |

The terrain debug keyword runs every part on every pixel, so each debug
picture stays complete. Its frame cost says nothing about the shipped shader.

Then the two halves:

| Pixel | Executes after the front half |
|---|---|
| Rock (m near 1) | `TmRock` (about 60 noise calls, 4 strata taps), `TmStoneCover` when stone > 0. `TmEarth` too when ew > 0 and the pixel is in the scree band (`scr`). |
| Granular (soil, sand, gravel, scree) | Coat block: `TmCoatBump`, `TmSoil` / `TmSand` / `TmSnow` for every weight > 0.02, `TmFloorCover`, `TmLitter`, `TmMicro`, two fleck branches, `TmEarth` on banks. |
| Cover (grass, moss, litter, snow) | The same coat block. `TmGrass` and `TmLitter` are the heaviest parts; `TmLitter` runs about 47 noise calls when forest cover > 0.01. |

After both halves every pixel gets its tone and grade, and `TmWet` below 4.8 m
above water.

The rock and coat halves are separate `if`s, so a blend pixel (0.01 < m < 0.99)
pays for both. In a wave that mixes rock and coat pixels, every lane pays for
both.

Effects that keep their cost when their weight is near 0:

- **Noise helpers are mostly fine.** `OrgLN2`/`OrgLN3` with a weight branch out
  at weight 0.
- **Weight-1 calls always run.** Calls that pass weight 1 run even when the
  term is faded by a factor outside the call, such as the ground-index noise
  in `TmGroundAt`. The coat and ground fades multiply the result, not the call.
- **Coat materials cost the same at any visible share.** Each runs fully at a
  weight of 0.02, which is barely visible.
- **Values kept for later cost every pixel.** The GPU reserves room for the most
  values the shader ever holds at once, and every pixel pays for it, also where
  no branch is taken. Work a value out where it is used, or pack it. The
  compiler also joins two equal expressions and holds the first result until
  the last use. It also sees through packing done with shifts and `|` and keeps
  the parts; `PackBytes` adds, which it does not see through. Instruction counts
  do not show this cost.
- **Fades shrink strength, not work.** `TmGroundFar`, the fall line and the
  `TmMicro` octaves (`gfw`, `OrgFade`) reduce strength smoothly but run their
  full body above 0.
- **`TmStoneCover`** computes all five covers (moss, lichen, stain, dust,
  frost) whenever stone > 0.01.
- **Divergence.** In mixed waves, every branch taken by any lane is paid by all.

Inputs that decide the base material, as opposed to only modifying it:

| Input | Decides | Only modifies |
|---|---|---|
| Ground index (forest.a, `TmGroundAt`) | material colour, height, repose, coat weights `gd.k` | |
| Biome coats (`_StabbyCoat`) | grass / soil / sand / snow weights | |
| Strata + slope + `rockMix` + stone | rock vs coat (`m`) | |
| Forest (rgb) | litter cover, canopy tint | floor depth |
| Water level | sand on shores (`sb`), growth | wetness |
| Tone (`TmTone`), fall line, curvature, ground patch | | colour only; land and curvature tone every ground surface, roads and paving included (`tmLandT`), the ground patch only the plant coat |

So three inputs (ground index, coats, strata/slope) and two more
(forest, water) all decide what a surface is. That is the duplication to remove.

## 2. Target ownership

- **The ground-material index owns what a surface is.** One id per texel, from
  `content/materials.json`.
- **One library.** The four coats (grass, soil, sand, snow) and the litter
  kinds become ordinary library entries with a `ground` block. Several already
  exist that way (`needle-litter`, `leaf-litter`, `moss`, `sand`, `snow`).
- **Biomes pick materials at generation time only.** Biome rules choose the
  index (and its neighbour weights) in the bake; the shader never reads coat
  weights again. `_StabbyCoat` goes away.
- **Rock is a material too.** Steep or stony texels get a rock-family id; the
  strata colour stays a property of the rock path.
- **Keep the index where it is.** It stays in the forest texture's alpha (now
  read by `TmGroundAt`), not in mesh vertices. The per-vertex experiment
  (d6b7e0fe) is not the plan.

### Identity and modifiers

Every input the terrain pixel reads is one of two kinds:

| Input | Kind | Where it lives |
|---|---|---|
| Coat (grass, soil, sand, snow) | identity | baked: `coat-*` library entries, chosen per zone |
| Forest litter (needle, leaf) | identity | baked from the forest cue (`surface.litter`) |
| Shore sand | identity | baked from height above water (`surface.shore`) |
| Authored ground layers | identity | baked, as before |
| Strata colour | rock appearance only | `rk`, used for rock and rock-tinted materials |
| Wetness, damp | modifier | runtime, from height above water |
| Growth (bare silt by water) | modifier | runtime, `TmGrowth`; kept at runtime because it follows the water level texture |
| Canopy tint, grass suppression under trees | vegetation modifier | runtime, from forest density |
| Biome tone, mottle, fall line, distance shading | modifier | runtime |

The shader no longer reads forest RGB to decide what a ground material is.
Forest RGB still shades litter (darker under dense canopy) and tints grass,
which are modifiers.

Coat entries carry `biomeTone: true`. They give the coat kind and body, but
their colour comes from the biome palette, not the library, so open ground
keeps its biome tone.

## 3. Three family paths

Each library entry names a family: `rock`, `granular` or `cover`.

- **Per pixel.** `TmGroundAt` reads the 4 index taps once and returns coat
  weights, family weights, library colour, litter cover and leaf share. The
  terrain pass runs one `[branch]` block per body family with weight:
  cover (grass, snow) and granular (soil, sand). Litter keeps its own branch on
  its cover. A cover material that covers only part of the ground (litter) also
  opens its base coat's family.
- **Family bodies (later steps).**
  - Rock: today's `TmRock`, with stone cover folded in as cover materials.
  - Granular: `TmSoil`, `TmSand` and `TmEarth` merged into one parameterised body
    (grain size, pebble share, ripple).
  - Cover: `TmGrass`, `TmLitter`, moss and snow as one body parameterised by
    blade or flake.

### Covering fields

The old single `height` is split into library fields. None of them is terrain
elevation.

- How a material ends is one rule (`GroundMeet.hlsl`) read from facts the
  library already holds. Pieces you can see end whole: plant blades while
  their grain is wider than a pixel, the stones of a `stones` tile while the
  tile's thickness is more than a few pixels, and the pebbles of a soil.
  Everything else is a film and thins out with its share; its `normal`
  (relief) only modulates the thinning, and below a pixel the border is the
  plain average. A soil is both: its fine part ends as a film, and its pebbles
  lie on past it over sand and rock, whole, fewer and smaller as the soil's
  own share falls.
  Bare rock keeps sparse tufts where its slope would hold soil. A mineral
  crust ends the sward where its skin shows; lone tufts of full height stand
  on through it and thin out with its thickness.
  The tuft and crumb outlines of these borders are two shared tiles made in
  code (`BorderShapes.cs`, 40.96 m and 1.707 m wide, 5.6 MB each with mips).
  The ground and the grass scatter read the same tiles, so blades stand where
  the ground says they do, and the mips fade each size of outline.
  The scatter (`GrassScatter.compute`) takes 64 triangles at a time, numbers
  their candidate blades through and shares them evenly over 128 threads, so
  one large triangle does not hold up the rest. A first pass drops the
  candidates that distance, thinning, the view or a road rules out, without a
  texture read; only the others read the ground.
- `coverage` (0.1-1): how much of the material shows where it wins; the rest
  shows the coat underneath it, or the `under` material. Litter is 0.3.
- `under`: a ground material whose colour fills the uncovered part instead of
  the biome coat (litter names `forest-soil`, so brown soil shows between
  patches in any biome). Object contact tone reads it too.
- `edge`: the border profile.
  - `soft`: blends across the whole cell like the old bilinear coat texture,
    no break-up (the four biome coats).
  - `tufted`: normal width, coverage broken by noise of amplitude 0.35 (moss,
    turf).
  - `sparse`: normal width, amplitude 0.7 (litter).
  - `crisp`: normal width, no break-up (sand, snow, earths, gravel, debris).
- `warp` (0-1): where a warped material lies within 40 m (four diagonal
  index probes, read only where the record's wander flag says one can be in
  reach), the whole index lookup shifts by large-scale noise (the
  shared octaves near 135, 50 and 18 m) times the warp, so that material's
  edges wander tens of metres off the cell grid in patches. This is main's
  old snow-only coat warp, now available to any material. Snow is 1, sand 0.35.

### One transition rule

`TmCover(d, e) = saturate(d / e + 0.5)` is the one rule. It gives:

- each tap's border weight, with `d` its score less the top score and `e`
  from the edge profile;
- rock against ground (`m` via `dh`), as before.

Shore sand (`sb`) and the litter threshold are gone from the shader: both are
baked into the index, and their edges come from the same border weights.

### Junctions

Where 3 or 4 materials meet in the 4 taps, all 4 taps keep their weight: there
is no top-two cut. Every weight is a continuous function of position (score
less the running top score), so a material fades out as its score drops and
never pops. Coverage show-through uses the covering tap's own coat and biome
tone, so it does not depend on which neighbour is present.

### Probe bits

Each step has its own `_StabbyTmProbe` bit, so a bad look traces to its step:

| Bit | Reverts |
|---|---|
| 65536 | step 2: runtime shore sand (`sb`) and forest-RGB litter (`TmFloorCover`) on top of the index |
| 131072 | step 3: both family blocks always entered, per-coat `if` decides as before |
| 262144 | step 4: one border width for every edge, flat coverage |

`_StabbyCoat` cannot come back under a probe: the texture is no longer built.

## 4. Modifiers and tiers

- **Modifiers only change the chosen material's output.** Wetness, snow
  dusting, contact darkening, tone, fall line and distance shading never pick
  a material.
- **Tiers branch on `fp`** (screen size per pixel, rule 12), not on fades:
  - near: full family body;
  - mid: family body without the fine octaves and fleck passes;
  - far: material colour, `TmGroundFar` and fall line only.

  The shared octave fade still sets the blend width at each tier boundary, but
  the tier's own work is behind a real branch.

## 5. Fine structure

Pebbles, sand grain, moss cushions and litter leaves can come from small
code-generated atlases built at load (rule 11 allows these). No source
texture files. One atlas tap replaces several noise octaves in `TmLitter` and
`TmPebbles`.

## 6. Measured so far (b/shader-split)

| Variant | Forest | River | Near |
|---|---|---|---|
| main 79a4cdfe (2 runs) | 26.68 / 26.64 | 24.19 / 23.64 | 20.49 / 20.84 |
| `[branch]` on main's rock `if` | 26.52 / 26.18 | 24.09 / 23.31 | 18.33 / 20.76 |
| rock moved after the coat block (shipped) | 22.60 / 22.37 | 17.87 / 17.60 | 17.94 / 17.08 |
| + coat colour rebuilt from grass + sand weight | 22.80 / 23.01 | 17.38 / 17.30 | 15.95 / 17.46 |
| + `[branch]` on rock | 22.87 / 23.06 | 18.19 / 17.93 | 16.39 / 14.92 |

Earlier bisect on the same pass: compiling out `TmRock`, the coat materials or
`TmLitter` each saved 3-5 ms forest, 7-8 ms river and 5-7 ms near. The
pixel shader sits at a register cliff: any one of the three peaks sets it.

### Steps 2-4 (b/material-owner)

2160p GPU ms on seed 3, main 7b52cb4d against the branch, alternated runs
(main, branch, main, branch):

| Variant | Forest | River | Near |
|---|---|---|---|
| main | 22.42 / 22.81 | 17.87 / 17.39 | 16.32 / 13.97 |
| steps 2-4 | 22.06 / 21.97 | 16.97 / 16.98 | 14.80 / 16.32 |

About -0.6 ms forest and river; near is within its run-to-run noise.

DXBC of the terrain pixel shader (temps / instructions / texture ops):

| Variant | Temps | Instr | Tex |
|---|---|---|---|
| main | 59 | 19606 | 69 |
| steps 2-4 | 60 | 19698 | 63 |
| both family blocks forced on | 60 | 19663 | 63 |
| rock only | 58 | 15892 | 62 |
| rock + granular | 60 | 17810 | 63 |
| rock + cover | 60 | 17972 | 63 |

`[branch]` per family does not lower temps: either body block alone already
reaches the peak, and rock alone is only 2 lower. Splitting into passes is not
worth pursuing on this evidence; the saving comes from skipping work, not from
occupancy.

### Skipping work no pixel shows (b/coat-cost)

Frame ms at 2160p on the desktop, seed 3 at 2048. Main 63281959 and the branch
drawn in turns in one run: medians of three pairs, the whole run done twice.
Two copies of the same shader differ by at most 0.07 ms.

Far is at 12640, 165, 10940, heading 15, 12 degrees down. Spawn (11528, 11520,
heading 0), far, low (far's place and heading, level) and forest edge (6454,
6014, heading -135) stand at eye height on the ground. Mountain top is at
13027.5, 1839, 8325, heading -25, 7 degrees down.

| View | Main | Branch | Saved | by lookup | by shared parts | by sun shadow and gust |
|---|---|---|---|---|---|---|
| spawn | 9.93 / 10.22 | 9.56 / 9.77 | 0.41 | 0.41 | 0 | 0.04 |
| mountain top | 8.72 / 8.75 | 8.12 / 8.02 | 0.67 | 0.23 | 0.23 | 0.21 |
| far | 12.29 / 12.27 | 11.22 / 11.29 | 1.02 | 0.86 | 0.11 | 0.05 |
| far, low | 10.49 / 10.56 | 9.80 / 9.89 | 0.68 | 0.40 | 0.25 | 0.03 |
| forest edge | 10.95 / 10.93 | 10.37 / 10.41 | 0.55 | 0.50 | 0.02 | 0.03 |

The picture is the same. Six views without anything moving over the ground
differ from main in 3 to 175 of 1.2 to 6.6 million bare ground pixels, all but
a few by one level. Main against itself: 0 to 13.

The cost was work shared by all ground, not one coat. Saved by turning a part
off on main (a shader with extra switches, slower than main's own: read it as
a ranking, not as ms to gain):

| Part | Spawn | Mountain top | Far | Far, low | Forest edge |
|---|---|---|---|---|---|
| ground lookup | 1.31 | 1.15 | 1.91 | 1.51 | 1.39 |
| of it blending four cells | 0.49 | 1.00 | 1.44 | 1.36 | 0.76 |
| of it noise | 0.08 | 0.14 | 0.13 | 0.49 | 0 |
| of it roaming borders | 0.13 | 0.27 | 0.37 | 0.38 | 0.28 |
| of it stone heights | 0.02 | 0.03 | 0 | 0.20 | 0 |

What is left, on the branch's own shader, in one run with the GPU to itself.
The last two columns are shares of the frame: the desktop's far, low view, and
the laptop's far view at 1080p on main c580724d, whose camera is close to it but
not the same.

| Turned off | Spawn | Far | Far, low | Desktop share | Laptop share |
|---|---|---|---|---|---|
| (whole frame) | 9.66 | 11.27 | 9.92 | | |
| terrain | 0.31 | 3.18 | 4.84 | 49 % | 53 % |
| surface detail | 2.25 | 5.61 | 4.42 | 45 % | 33 % |
| foliage | 1.08 | 0 | -1.06 | | |
| detail and foliage | 4.90 | 6.00 | 4.50 | | |
| rock | 0 | 2.15 | 1.15 | 12 % | 5 % |
| ground lookup | 0.55 | 1.47 | 0.97 | 10 % | 13 % |
| all coats | 0.35 | 1.07 | 0.89 | 9 % | 14 % |
| micro | 0.21 | 0.45 | 0.44 | 4 % | 5 % |
| prelude | 0 | 0.36 | 0.14 | 1 % | 5 % |
| coat bump | 0.17 | 0.19 | 0.29 | 3 % | 3 % |
| litter | 0.47 | 0.16 | 0.07 | 1 % | 1 % |

Grass in front of the ground is cheaper than the ground it hides: with foliage
off, the far, low view takes 1 ms longer. At spawn hiding the terrain saves 3 %
here and 30 % on the laptop. Why is open.

The four index loads stay separate: a gather needs shader model 5 and one more
sampler, and the near variant already uses all 16 that D3D11 allows. A new
texture in this pass has to share a sampler.

## 7. Migration

| Step | Change | Look | Cost estimate |
|---|---|---|---|
| 1 | Rock after coat (done) | none | -4 / -6 / -3 ms |
| 2 | Fold coats and litter into library entries with `family` and the covering fields; bake writes only the index | small: coat borders follow index borders | bake only |
| 3 | Shader reads family from the index; `[branch]` per family; drop `_StabbyCoat` | small at borders | measured: +1 temp, -0.6 ms forest and river |
| 4 | `TmCover` transition rule replaces `m`/`dh`, `sb` and the litter threshold | visible at rock-grass and sand-grass edges; needs Zach's look check | neutral |
| 5 | `fp` tiers with real branches (near / mid / far) | none if tier edges sit where fades already reach 0 | -1 to -3 ms in far-heavy views |
| 6 | Modifiers take the chosen material only; `TmStoneCover` becomes cover materials | moss and lichen on stone move to library entries | small |
| 7 | Atlas-backed pebbles, grain and leaves | grain pattern changes, same scale | -1 to -2 ms in forest |

Steps 2-4 change the look and should land together, behind a probe bit, with
before/after shots. Steps 1, 5 and 6 should be look-neutral.
