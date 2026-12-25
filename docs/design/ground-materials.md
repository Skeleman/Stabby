# Ground materials

Audit of the per-biome ground lists (`b/ground-lists`, not yet merged) and the
library ground materials, with a ranked change list. It feeds the roadmap row
"Ground material profiles"; nothing here adds a parallel system.

Line numbers in `TerrainMaterials.hlsl` are from `origin/b/ground-lists`
(d2542639); other files are from main. Colours are sRGB hex as diffuse daylight
albedo; L is linear luminance (0 to 1), the number that decides whether two
layers read apart after lighting.

## 0. Indexed ground (GV 356)

The per-biome lists are now rules, not layers. Sections 1-3 describe the old
4-layer path and are kept as history.

- Generation (`SurfaceDetail.GroundIndices`) picks one ground material per
  cell. A biome lists any number of rules (`surface.ground`). Each rule ramps
  on slope, height above water, forest, altitude and rest grade, jittered by
  the "ground" stream. The last passing rule wins, so content order is the
  priority. The index is a rank in `MaterialLibrary.GroundTable` (materials
  with a `ground` profile, max 63); 255 means no material, so the biome coat
  shows. It is stored in the chunk after the rest byte.
- The forest texture alpha carries the index, with three 2x2-majority mips
  built when the look loads. Each texel is a code: bits 0-5 the index (63 =
  none), bit 6 the wander flag, set where a material with `warp` lies within
  40 m (`SurfaceDetail.FlagWarp`). `TmGroundTaps` and `SurfaceDetail.GroundKind`
  give back the index, 255 for none.
- `TmGroundAt` (`BiomeField.hlsl`) loads the 4 nearest indices at the mip
  that fits the footprint. Each material scores its bilinear weight, plus
  shared 50/18/1 m noise, plus its profile `height`. The highest score wins
  over a footprint-widened band. Where all 4 name one material nothing is
  scored: that material is the answer. Terrain, grass, object coats and
  contact colour all read this one result.
- The profile holds the coat kind, `height`, `repose` (the rock rule's n.y
  limit) and `far` [streak, patch]. Far structure is one rule for every
  material: as the fine grain fades, the terrain hands over to tone streaks
  along the fall line, colour patches with neighbouring materials, and
  macro-normal shading (`TmGroundFar`).

## 1. How a ground pixel gets its look today

- A list layer holds only a colour and a coat kind (`TerrainLook.Ground`,
  `TerrainLook.cs` on the branch). `TmGround` (1037-1075) picks layers by
  slope, height above water, forest and altitude ramps and returns colour
  `c`, cover `a` and coat weights `k`.
- `TmEvaluate` (1107-1109, 1126) replaces the coat colour with `c` and the coat
  weights with `k`. Structure then comes from the four coat functions, so
  every material shares the grain of grass, soil, sand or snow.
- Rock covers the result by slope only: vertex `rockMix` is
  `saturate((slope - 0.25) / 0.35)` (`TerrainLook.cs:74`), and
  `m = saturate((rockMix - 0.5) * 1.6 + 0.5 + noise)` (1147). By about slope
  0.53 (28 deg) the ground is fully rock.

## 2. Why the A/B barely changed the picture

| # | Cause | Where | Effect |
|---|---|---|---|
| A | Soil coat pulls every base halfway to one fixed brown (`lerp(base, (0.16, 0.11, 0.07), 0.5)`) | `TmSoilTone` 500-505, used by `TmSoil` 671 and `TmGrass` dirt 588 | needle litter, leaf litter, wet loam, peat and loam all land at L 0.064-0.094, around #5f4e3c. Five materials become one. Gravel and sun-mud are pulled darker and browner. |
| B | Forest floor cover replaces the list colour with hard-coded litter, humus, cone and moss colours, keeping only 40 % of the base luminance | `TmLitter` 886-990 (colours 905-962, luminance match 983-985) | in forests, most of the map, the needle and leaf litter entries barely show |
| C | Sand blends at least 50 % toward the one global `_StabbySand`; snow ignores its base and uses `TmSnowAlbedo` | `TmSand` 745, `TmSnow` 777, `TmSnowAlbedo` 611 | the sand and snow entries' colours do almost nothing |
| D | The grass coat desaturates the base by 28 % and warms it, and grass blades cover it | `TmGrassGreen` 543-549 | moss and dry grass move toward the old biome grass |
| E | Slope ramps sit inside the rock band. Gravel on tundra [0.5, 0.8], shrubland [0.45, 0.75], steppe [0.6, 0.9] and temperate forest [0.7, 1.1] starts where `m` is near 1. Alpine gravel [0.35, 0.6] and desert gravel [0.25, 0.5] are mostly covered. | `materials.json` `surface.ground`; `TerrainLook.cs:74`; hlsl 1147 | all 7 gravel layers are invisible or mostly covered (cold desert [0.3, 0.6] too) |
| F | Snow falls with slope (alpine [0.9, 0.5]) while rock rises from 0.25. At altitude most terrain is steeper than 0.4, so rock wins. Nothing lets a snow or debris layer lower `m`. | hlsl 1147; `Terrain.cs:868` (`max(col.w, lift, stone)`) | high mountains read as bare strata, and snow shows only on flats |
| G | Small coverage. No list has an unconditional base layer, so everything outside the ramps still shows the old biome coat (for example the steppe flats, since dry grass only rises on slope [0.12, 0.35]). | `surface.ground` | most of each biome looks unchanged |
| H | Adjacent layers are too close in value. Boreal litter 0.046 against moss 0.091; wetland peat 0.019 against loam 0.009. Under canopy shade and tonemapping both fall near black, where a 2x difference reads as about one step. | `materials.json` 370-390 | changes register only as hue shifts in shadow |
| I | The look's saturation knee (0.65, `LookColor` in `Look.hlsl:10`) softens strong hues such as red earth and sphagnum | `look.saturation` | minor. Keep it, and author real hues rather than over-saturated ones. |

Rule for new entries: layers that sit next to each other differ in L by at
least 1.6x, or in hue by at least 30 deg with similar chroma.

## 3. Per biome: real ground cover against the current list

The current base is the biome coat colour from `surface.tones[].coat`. Shares
are rough cover fractions of unforested, unrocky ground in each real-world
analogue.

| Biome (analogue) | Real cover and share | Target palette | Current base + list | Gap |
|---|---|---|---|---|
| tundra (Low Arctic, summer) | lichen mat 35, sedge/cotton-grass turf 30, dwarf heath 15, wet moss 10, frost-boil gravel 10; snow patches | lichen #b9b79a, sedge #8a8650, heath #4e4a30 (autumn #8a5034), frost gravel #7a7060 | snow coat #b9c4c2 (base is snow); moss on altitude < 120 m; gravel at slope 0.5-0.8 | Reads as a snowfield. No lichen and no heath, and the gravel is hidden. |
| boreal (taiga) | feathermoss 45, dwarf shrub 20, needle litter 20, reindeer lichen 10 (dry pine sand), bare podzol 5 | moss #6e7a36, blueberry/lingonberry #4e4a30, litter #63492f, lichen #b9b79a, podzol #9a948a | grass #343a2a; needle litter, moss, snow > 560 m | Moss is too dark, and litter against moss is 0.046 against 0.091. No lichen or shrub. |
| boreal/bog | sphagnum 60 (green #8c8a3c, red #8a4a32), sedge 20, pools, dwarf pine | as at left | same as boreal | needs sphagnum and sedge |
| temperate-forest (oak/beech) | leaf litter 60, herbs/ivy/bramble 25, humus 10, moss on roots 5 | litter #7a5434 (beech copper #9a6236, wet #4e3a28), herbs #4a5e2c, humus #3a2c20 | grass #5a8a46; leaf litter, moss, gravel (hidden) | Litter is replaced by `TmLitter`, and there is no herb layer. |
| temperate-forest/meadow | sward 80, bare trodden soil 10, molehills | sward #6a8a3a, soil #6a5440 | same as forest | fine on the base grass, but needs trodden soil |
| temperate-rain (Pacific NW) | moss carpet 55, fern/herb 25, wet litter 15, rotting wood | moss #6e7a36 to #85903c, fern #4a5e2c, litter #4e3a28 | grass #2a6a38; moss, wet loam near water | The base is a saturated green that no real floor has. No fern layer. |
| steppe (Kazakh/Pontic) | tussock grass 65 (summer straw), bare chestnut soil 25, stony 10 | straw #b4a272, spring #8a9a5a, kastanozem #8a7458, gravel #8f877a | grass #98a665; dry grass at slope 0.12-0.35, gravel (hidden) | The flats keep the green base. No soil between the tussocks. |
| shrubland (garrigue/chaparral) | stony red or pale soil 40, dry grass 30, shrub litter 30 | terra rossa #9a5636, limestone gravel #b0aa9c, straw #b4a272, litter #6a5a44 | soil #9a7a58; dry grass on flats, gravel (hidden) | Neither red earth nor pale stone; reads as generic tan. |
| desert (Sahara) | dune sand (erg) 30, reg pavement 40, hamada rock 20, clay pan 10 | dune #d4ae7c, pavement #6e5440 over #b89a74, clay pan #cfc2a8, salt #e4ddd1 | sand #e2c592; gravel at slope 0.25-0.5, sun-mud near water | Sand is shader-locked. No dark varnished reg. Sun-mud is the adobe colour, too orange for playa. |
| savanna (East Africa, dry season) | golden grass 70, red earth 20, burnt patches 5, termite mounds | grass #c8b07a, laterite #9a5636, burn #3a3430 | grass #c49a4e; dry grass, sun-mud near water | No red earth, which is the defining savanna read |
| tropical-forest | thin leaf litter 60, seedlings/herbs 20, red clay 10, buttress roots | litter #6a4630, dark #3e2c1e, clay #8a4a30, herbs #4a5e2c | grass #6f8f28; leaf litter, moss near water | The base is bright yellow-green. No red clay. |
| cold-desert (Gobi/Great Basin) | gravel pavement 45, silty loess 25, sage scrub ground 20, salt or clay pans 10 | pavement #8a8070, loess #b8aa90, sage soil #8a7458, salt #e4ddd1 | sand #b9b19c; gravel at slope 0.3-0.6 (mostly hidden), sand on flats | Close in hue; needs pans and pavement on the flats. |
| alpine (Alps, summer) | sedge turf 35, scree/debris 30, rock 20, snow/firn 15 | turf #7d7f4a, scree = local rock, snow #eef1f4, old snow #d9d8d2 | soil #8c9180; gravel at slope 0.35-0.6, snow 650-800 m | Rock covers both layers (E, F). No turf, and the base reads as grey soil. |
| alpine/heath | heather/crowberry 50, turf 30, lichen 20 | heath #4e4a30 / #5a3e34, turf #7d7f4a, lichen #b9b79a | grass coat; same list | Heath already exists in shader code as a hard-coded colour (`TmSnow` 788-790), not as a material. |
| wetland (fen/marsh) | sedge/reed 40, sphagnum or moss 25, peat 15, mud 10, water | sedge #8a8650, sphagnum #8c8a3c, peat #3e2f22, mud #5e5444 | grass #46982e; peat, wet loam, moss | Peat and loam collapse together (A). The base is an unreal saturated green. |
| mangrove | tidal mud 60, leaf litter 15, algal film 10, shell sand 15 | mud #5e5444 (dry #7a6e5a), litter #4a3a28, algal #4a5038 | grass #5e5538; wet loam, moss | Mud should be the base, and moss is wrong in the intertidal zone. |

## 4. Per library ground material

Today every entry is a colour plus a borrowed coat (grass, soil, sand or
snow). The target column is the profile each entry should carry once
"Ground material profiles" lands: grain kind (pattern on the shared ladder
`OrgF(k)`, never its own wavelength), normal strength, roughness and albedo
variance.

| Entry | Represents | Current colour (L) / coat | Target colour (L) | Target grain | Wrong now |
|---|---|---|---|---|---|
| needle-litter | spruce/pine needle mat | #4a3a28 (0.046) / soil | #63492f (0.076), fresh #8a6440 | fibrous: fine oriented strands, cones as sparse flecks, normal 0.5, rough 0.85 | soil pebbles and clods are the wrong structure; flattened by A |
| leaf-litter | oak/beech leaf mat | #5b4630 (0.068) / soil | #7a5434 (0.107), beech #9a6236, wet #4e3a28 | leafy: overlapping flat plates (the `TmLitter` leaf term), strong albedo variance 0.18 | hue too grey; replaced by B |
| moss | feathermoss carpet | #4d5a2c (0.091) / grass | #6e7a36 (0.175) | cushion: soft bumps, no blades, normal 0.35, rough 0.95 | too dark and olive; grass blades and desaturation (D) |
| dry-grass | summer straw sward | #b49d60 (0.347) / grass | reached; `groundLightnessCap` (materials.json) holds open town ground within 18 L* of the paving it borders | blade (keeps the grass coat) | none |
| gravel | mixed pebbles | #857f74 (0.214) / soil | local rock colour from strata, ±10 % | pebbly: 2 pebble octaves (the `TmSoil` pebbles), normal 0.8 | the pebbles use a fixed stone colour (`TmSoil` 673), not the local rock |
| sand | quartz sand | #c2ac84 (0.426) / sand | #c9b08a (0.453); dune #d4ae7c | granular + ripples (keeps the sand coat) | the entry is half overridden by `_StabbySand` (C) |
| peat-ground | bare peat | #2e2418 (0.019) / soil | #3e2f22 (0.032), dry crust #5c4a36 | smooth with fibre: low normal 0.2, wet sheen rough 0.4 | soil pebbles on peat; lifted to loam by A |
| wet-loam | wet mineral soil | #1e1711 (0.009) / soil | #3a2e24 (0.030) | smooth clods, wet rough 0.35 | far below real wet soil (about 0.03-0.08) |
| sun-mud | adobe brick mud (kit) | #ad8862 (0.274) / soil | keep it for adobe | none | used as playa and riverbank mud; the adobe hue is wrong for both |
| snow | fresh snow | #e4e8ec (0.79) / snow | #eef1f4 (0.876); old #d9d8d2 | keep the snow coat | its colour is ignored (C) |
| loam | humus / chernozem | #33271c (0.022) / not listed | #3a2c20 (0.028) | crumb: fine clods, normal 0.4 | unused in lists |

New entries, each reusable by several biomes and by objects and roofs:

| New entry | Colour (L) | Grain | Used by |
|---|---|---|---|
| lichen-mat | #b9b79a (0.465) | cushion, coarse cells | tundra, boreal (dry), alpine/heath, cold-desert rocks, roof turf |
| sphagnum | #8c8a3c (0.241), red #8a4a32 | cushion, fine | wetland, boreal/bog, tundra wet |
| heath | #4e4a30 (0.067), flower #5a3e34 | twiggy: dense short strands | alpine/heath, boreal, tundra, moorland. Replaces the hard-coded heath in `TmSnow` 788. |
| sedge-turf | #8a8650 (0.230) | blade, tussocky | tundra, alpine, wetland edges, steppe hollows |
| herb-floor | #4a5e2c (0.096) | broad-leaf: low plates | temperate forest, rainforest, tropical floor |
| red-earth | #9a5636 (0.138) | crumb + sparse pebbles | savanna, shrubland, tropical clay, roads in those biomes |
| dry-earth | #8a7458 (0.186) | crumb, cracked | steppe, shrubland, cold-desert, trodden paths |
| desert-pavement | #6e5440 (0.100) on #b89a74 | pebbly, packed and varnished | desert/reg, cold-desert |
| clay-pan | #cfc2a8 (0.547) | smooth, polygon cracks | desert and cold-desert basins (next to the existing salt-crust) |
| tidal-mud | #5e5444 (0.091), dry #7a6e5a | smooth, wet sheen | mangrove, wetland shores, estuaries |
| stone-debris | local rock colour | pebbly, coarse and angular | alpine/scree, cliff foots everywhere (the debris entry in the roadmap row) |

Existing entries to reuse rather than duplicate: `salt-crust` (#e4ddd1) for
salt pans and `scorch-ash` for burnt savanna.

## 5. Target lists

There are three slots today (`TmGround` loops `l < 3`; 96 slots = 32 biomes
x 3). Slot 1 is an unconditional base (fixes G); later slots are ramps
placed below the rock band (slope < 0.35) or rules that can lower `m`.

| Biome | Base | Layer 2 | Layer 3 | (4th, if slots grow) |
|---|---|---|---|---|
| tundra | lichen-mat | sedge-turf (near water) | heath (slope 0.1-0.3) | stone-debris |
| boreal | moss | needle-litter (forest) | lichen-mat (dry, low forest) | heath |
| boreal/bog | sphagnum | sedge-turf | peat-ground (near water) | |
| temperate-forest | herb-floor | leaf-litter (forest) | loam (forest, flat) | moss (near water) |
| temperate-rain | moss | herb-floor | leaf-litter (forest, wet) | |
| steppe | dry-grass | dry-earth (patch) | gravel (slope 0.2-0.35) | |
| shrubland | dry-earth | red-earth (region patch) | dry-grass (flats) | gravel |
| desert | sand | desert-pavement (reg zones, flats) | clay-pan (basins) | salt-crust |
| savanna | dry-grass | red-earth (patch, forest edge) | scorch-ash (rare patch) | |
| tropical-forest | leaf-litter | herb-floor | red-earth (slope 0.15-0.3) | |
| cold-desert | desert-pavement | dry-earth | clay-pan (basins) | salt-crust |
| alpine | sedge-turf | stone-debris (slope 0.2-0.35, plus foot of rock) | snow (altitude, may lower `m`) | |
| alpine/heath | heath | sedge-turf | lichen-mat | |
| wetland | sedge-turf | sphagnum | peat-ground (near water) | tidal-mud |
| mangrove | tidal-mud | leaf-litter (forest) | sand (near the sea) | |

Variants (bog, heath, meadow) need their own lists. `GroundOf` currently
looks up the root biome id only, and per-variant tones already exist.

## 6. Ranked changes

Cheapest high-impact first. Tags: content (JSON only), shader (view-time, no
bake change), generation (bakes, bumps `GeneratorVersion`).

1. **Skip the fixed-colour pulls where a ground layer covers.** Pass `gd.a`
   into the coats and scale `TmSoilTone`'s 0.5, `TmSand`'s global sand blend,
   `TmGrassGreen`'s desaturation and `TmSnowAlbedo`'s override by
   `1 - gd.a`. This alone separates litter, peat, loam and moss (A, C, D).
   Shader, about 10 lines.
2. **Make each list's first layer an unconditional base, and move slope ramps
   below 0.35.** Removes the leftover old coat everywhere (G) and makes
   gravel visible (E). Content only.
3. **Recolour the eight existing entries to the targets in section 4** and
   stop using `sun-mud` for ground; use the new `clay-pan` and `tidal-mud`
   instead. This gets the value spread and real hues (H). Content only.
4. **Let `TmLitter` take its leaf and needle tones from the covering layer.**
   Blend its hard-coded colours toward `gd.c` by `gd.a` and keep its
   structure, so the forest lists show through (B). Shader, small.
5. **Add the eleven new entries** (section 4), each with a coat for now
   (lichen-mat, sphagnum, heath and moss on grass with blades off; the earths
   on soil), and adopt the section 5 lists. Content plus a schema enum if
   needed. It reads best after changes 1 and 4.
6. **Snow and debris lower rock cover.** A layer flag (`coversRock`) feeds
   `m *= 1 - gd.cover * flag` before 1147, limited by slope (snow up to
   about 45 deg, debris up to its angle of repose, about 35 deg). This fixes F
   and gives the roadmap its debris read at cliff foots. Shader plus a small
   loader field.
7. **Gravel and stone-debris take the local strata colour** (sample
   `_StabbyStrata` at the pixel's band, as `TmRock` does) instead of a fixed
   hex, so scree matches the cliff above it, and one entry serves every rock
   kind. Shader.
8. **Ground material profiles** (the roadmap row): replace the four coat
   kinds with a grain kind per material (blade, granular, pebbly, fibrous,
   leafy, cushion, twiggy, smooth, crumb). Each is an existing coat or
   `TmLitter` or `TmStoneCover` term, moved behind a profile index with
   strength, roughness and albedo variance from the entry. All of them use
   the shared ladder, which also retires the per-coat `featureWavelengthM`
   (0.22 to 1.2 m in `surface.coats`), against rule 11's one shared
   frequency. Raise `GroundList.MaxLayers` to 4. Shader plus loader.
9. **Placement from shared derived fields** (moisture, exposure, organic and
   sediment build-up) in place of per-layer ramps, so lichen, sphagnum and
   debris land where they should. Generation.
