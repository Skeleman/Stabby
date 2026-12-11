# Terrain materials: audit and target

Design note for the terrain pixel path (`TmEvaluate` in
`unity/Assets/Viewer/Shaders/TerrainMaterials.hlsl`, ground index in
`BiomeField.hlsl`). Numbers are 2160p GPU base ms on the dev desktop,
FrameBudget poses forest / river / near, seed 3 at 2048.

## 1. Audit: what runs today

Every terrain pixel runs the same front half, whatever it ends up being:

- `TmCoatAt`: 5 coat-texture taps, plus a 1-3 octave warp and a 6th tap near snow.
- `TmTone`, jitter noise `jn`, water level, forest and strata samples.
- `TmGroundAt`: 4 index loads, 3-4 noise octaves, a border score per tap and
  up to 4 material reads. Then `TmFallLine` and `TmGroundFar`.
- Shore and sand noise (3 octaves), coat-weight sharpening, `TmGrowth`, the
  `br` break noise, `TmFloorDepth` under forest, rock mix `m`.

Then the two halves:

| Pixel | Executes after the front half |
|---|---|
| Rock (m near 1) | `TmRock` (about 60 noise calls, 4 strata taps), `TmStoneCover` when stone > 0. `TmEarth` too when ew > 0 and the pixel is in the scree band (`scr`). |
| Granular (soil, sand, gravel, scree) | Coat block: `TmCoatBump`, `TmSoil` / `TmSand` / `TmSnow` for every weight > 0.02, `TmFloorCover`, `TmLitter`, `TmMicro`, two fleck branches, `TmEarth` on banks. |
| Cover (grass, moss, litter, snow) | The same coat block. `TmGrass` and `TmLitter` are the heaviest parts; `TmLitter` runs about 47 noise calls when forest cover > 0.01. |

After both halves, every pixel runs tone, curvature and fall-line shading,
and `TmWet` below 4.8 m above water.

The rock and coat halves are separate `if`s, so a blend pixel (0.01 < m < 0.99)
pays for both. In a wave that mixes rock and coat pixels, every lane pays for
both.

Effects that keep their cost when their weight is near 0:

- **Noise helpers are mostly fine.** `OrgLN2`/`OrgLN3` with a weight branch out
  at weight 0.
- **Weight-1 calls always run.** Calls that pass weight 1 run even when the
  term is faded by a factor outside the call: the `br` snow octaves, the
  `TmCoatAt` warp octaves, the ground-index noise in `TmGroundAt`.
  The coat and ground fades multiply the result, not the call.
- **Coat materials cost the same at any visible share.** Each runs fully at a
  weight of 0.02, which is barely visible.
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
| Tone (`TmTone`), fall line, curvature, ground patch | | colour only |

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

## 3. Three family paths

Each library entry names a family: `rock`, `granular` or `cover`.

- **Per pixel.** The shader resolves the top two candidate materials from the
  index taps (today's border scores). It runs one `[branch]` per family that
  has weight. At most two families run, usually one.
- **Family bodies.**
  - Rock: today's `TmRock`, with stone cover folded in as cover materials.
  - Granular: `TmSoil`, `TmSand` and `TmEarth` merged into one parameterised body
    (grain size, pebble share, ripple).
  - Cover: `TmGrass`, `TmLitter`, moss and snow as one body parameterised by
    blade or flake.
- **One transition rule driven by material height** (the existing `height`
  field):
  - equal heights blend by border weight;
  - a higher material covers a lower one, using its own edge profile from the
    library (soft for snow, ragged for litter, crisp for gravel).
  - It replaces today's separate rules: rock mix `m` via `dh`, coat weights
    `cw`, the sand override `sb`, and the litter cover threshold.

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

## 7. Migration

| Step | Change | Look | Cost estimate |
|---|---|---|---|
| 1 | Rock after coat (done) | none | -4 / -6 / -3 ms |
| 2 | Fold coats and litter into library entries with `family` and `height`; bake writes only the index | small: coat borders follow index borders | bake only |
| 3 | Shader reads family from the index; `[branch]` per family; drop `_StabbyCoat` | small at borders | -4 to -6 temps; about -2 to -4 ms in pure-family views |
| 4 | Height transition rule replaces `m`/`dh`, `sb` and the litter threshold | visible at rock-grass and sand-grass edges; needs Zach's look check | neutral |
| 5 | `fp` tiers with real branches (near / mid / far) | none if tier edges sit where fades already reach 0 | -1 to -3 ms in far-heavy views |
| 6 | Modifiers take the chosen material only; `TmStoneCover` becomes cover materials | moss and lichen on stone move to library entries | small |
| 7 | Atlas-backed pebbles, grain and leaves | grain pattern changes, same scale | -1 to -2 ms in forest |

Steps 2-4 change the look and should land together, behind a probe bit, with
before/after shots. Steps 1, 5 and 6 should be look-neutral.
