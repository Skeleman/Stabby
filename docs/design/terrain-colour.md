# Terrain colour

Why a ground pixel has its colour, and the editor tool that answers it.
All colour below is view-time shader work; none of it changes generation.

## Tool

`Window/Stabby/Terrain Colour` (`unity/Assets/Viewer/Editor/TerrainColourWindow.cs`).

- Debug mode sets `STABBY_TERRAIN_DEBUG` and `_StabbyTerrainDebug` in both the
  Scene and Game views. Mode 0 disables the keyword, so the shipped variant has
  no debug code. Non-zero modes return before lighting, and post-processing is
  turned off on the main camera while a mode is active.
- Probe: click terrain in the Scene view, or Alt+click in the Game view during
  play. The probe re-renders the pixel once per debug mode and reads it back
  (`TerrainColour.Read`), then adds the CPU side: zone, palette blend,
  materials.json source, tone and coat kind.
- Swatches: one row per palette coat, biomes.json colour and zone tone, with
  flags for shared coats, repeated hexes, soil fallbacks, inherited tones and
  green hues. Ping opens the JSON entry. Write saves the hex
  (`Stabby.Content.ColourEdit`) and recolours the live view through the palette
  array and the tone table. A write changes content, so `BakeKey` changes too.
- Capture: `STABBY_CAPTURE_ONLY=materialviewer` writes `mv-*.png` with the panel
  drawn beside the view.

## Pipeline

| Stage | Where | Does |
|---|---|---|
| biome | `TerrainLook.cs:218` `PaletteSlot` | sea 0, no biome 1 (soil `NoBiomeSoil` 0x857560), else 2 + biome |
| palette | `TerrainLook.cs:202` `Palette` | root tone's coat material colour, else biomes.json colour |
| tint | `TerrainMaterials.hlsl:113` `TmBiomeRgb` | `_StabbyBiomeColors[slot]` of the 4 nearest cells, weighted by `TmBorderWeights` (86): the coat border rule, class weights cubed |
| coat | `TmGroundAt` (`gd.k`) | grass/soil/sand/snow weights of the winning ground materials; soil where none covers |
| ground | `TmGroundAt` (`BiomeField.hlsl`, `TerrainLook.Ground`) | one ground-material index per cell, picked at generation from the biome rules in `surface.ground` and stored in the forest texture alpha; the 4 nearest indices are height-blended per pixel from `_StabbyGroundC/P/R/F` (63 materials). Replaces the palette colour and coat weights where a material covers. See ground-materials.md section 0 |
| tone | `TerrainMaterials.hlsl:532` `TmTone` (4 biome texels at the border-warped UV, `_StabbyTones` by biome and variant, `TmBorderWeights` keyed by tone), applied at 1064 | zone tone x mottle x noise; zone falls back to its root (`Materials.cs:102`) |
| coats | `TerrainMaterials.hlsl:1142` | `TmGrass` 568, `TmSoil` 660, `TmSand` 741, `TmSnow` 774 |
| rock, earth | 1119, 1129 | `TmRock` 264, `TmStoneCover` 998, `TmEarth` 836 |
| patch | 1132, 1202 | `TmGroundPatch` 542; `albedo *= tf^2`, tf from land, patch and curvature |
| growth, silt | 1085, 1088, 1207 | `TmGrowth` 1024; silt greys grass and soil near water |
| wet | 1211 | `TmWet` 1029 |
| final | `VertexLit.shader:418` | `ContactGround`, then lighting and fog |

Grass blades take the same palette colour (`_StabbyBiomeColors` through `TmBiomeRgb`).

## Layers

Frequencies use the shared ladder `OrgF(k)`. Each octave fades by footprint:
`OrgFade = saturate(2.5 - 2.5 * freq * fp * surface * OrgRefPx)` (`Organic.hlsl:139`),
and `OrgRungW` gives the rung weights (mode 43).

- Tone (`TmTone`): two-scale noise sets the mottle; its fine term fades at 3.1x the tone frequency.
- Coat bump (`TmCoatBump`): fBm normal at `TmCoatF` = OrgF(-2), 3 octaves.
- Rock relief (`TmRockRelief`), wall beds (`TmWallBeds`, `TmGroove`, `TmChip`, `TmWallCrack`): strata-aligned ridges and cracks on steep faces, faded per rung.
- Micro (`TmMicro`): LN2 at 0.125, 0.333 and 1 /m; the normal flattens on slopes.
- Fleck and pebbles (`TmFleck`, `TmPebbles`): hashed cells; they fade at 4x their cell frequency.
- Lichen (`TmLichen`): LN2 at 0.37, 1.4 and OrgF(1) on rock; fades with rung 2.
- Litter (`TmLitter`): LN2 at 0.5 and 1.6 under canopy; the moss tint is green.
- Stone cover (`TmStoneCover`): LN3 at 0.6 plus a flattened OrgF(1) layer on stone tops; its moss is green.
- Floor cover (`TmFloorCover`): canopy depth `fo` x LN2 at 0.42 and 1.1.
- Swash (`TmSwash`): shore band LN2 at 0.06, 0.45 and 1.4.
- Snow (`TmSnow`, `TmSnowLie`): coat weight w plus hollows.
- Ground patch (`TmGroundPatch`): noise at 0.055 to 0.9 x w for wet and dry; it tones the plant coat only, while land height and curvature tone every ground surface. On grass `TmGrassPatch` adds worn and drift at 0.6 to 5.3 x w.
- Growth (`TmGrowth`): water height band; wet LN2 at 0.11 and 0.8.
- Ground lists (`TmGround`): each layer's rule product is thresholded at 0.5 with a narrow smoothstep, pushed by LN2 at OrgF(-5) (two salts, one per layer, the third their negative) plus faded OrgF(-4) and OrgF(-1) rungs, so edges are hard and ragged. Mode 60 shows the ground colour.

Rock kinds (granite, limestone, sandstone, basalt, shale) are library materials; a stratum's `rock` names one and inherits its colour unless it sets its own, and objects name the same ids (the dry-stone wall is limestone). Soil depth and fertility have no GPU field, so slope and water height stand in.

## Probe bits

`_StabbyTmProbe` disables terms for cost probes: 2 rock parallax, 4 rock relief,
8 wall beds, 16 rock grain, 32 coats, 64 litter, 128 micro and fleck,
256 floor cover, 512 jitter and tone, 1024 earth, 2048 stone and wet, 4096
grass blade, 8192 ground lookup, 16384 coat bump, 32768 fewer parallax steps.
The editor's frame budget has a layer for each (`lookup` for 8192).
