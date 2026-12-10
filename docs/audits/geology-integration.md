# Geology integration review (main, read-only, 12-10)

Scope: how plates, RockMass, hardness, rock kind, strata and erosion output reach consumers.
Paths are under src/Stabby.World unless prefixed. Lanes b/plate-switch-on (coast taper) and
b/deposit-materials (sediment field into materials) are excluded from cards.

## Headline
- Only Erosion and Hydrology.CarveBeds read the owner RockMass.Hardness (RockMass.cs:277-299).
  Every surface and feature consumer reads StrataField, a height-based second copy of hardness
  (Materials.cs:761-800) that ignores plates, lift, fold and plutons (RockMass.cs:150-237, 301-307).
- Rock kind has three copies: RockBody.Rock (RockMass.cs:48-142, read only by WorldFile:61 and checks),
  GeoFields.KindAt (GeoFields.cs:78-98, from sketch uplift thresholds), MaterialLibrary.Sedimentary
  (Materials.cs:382-385, from strata offset).
- The RockMass object is dropped after generation; GeneratedWorld keeps only RockBodies
  (WorldGenerator.cs:145-182), so later stages cannot read the owner.

## 1. Sample function, meshing, LOD
- Reads: TerrainDetail offsets from lib.Offsets (Detail.cs:30; Materials.cs:483-502, stream "strata",
  FaultBlocks 504-510); Bands from StrataField.Hardness(0, h) (Detail.cs:58-63). NearField.Fine scales
  gullies, rock noise and crags by band hardness at b+off (NearField.cs:868-907, 960-968); crag kind
  uses Sedimentary(off) (NearField.cs:906). Relief uses biome families, not rock.
- Duplicates / old model: hardness by world height plus offset (rule 2 wording) instead of z_rock.
- Plates on: fine detail, crags and gullies ignore plutons and folded beds; a granite pluton under
  soft beds gets soft-rock gullies. LOD itself is fine: one sample with the fade at NearField.cs:562.

## 2. Hydrology
- Reads: CarveBeds uses RockMass.Hold(rock.Hardness(cell, surface)) (Hydrology.cs:696-735), a correct
  owner read; Hydrology.Build gets rock at WorldGenerator.cs:164.
- Old model: FindFalls uses stage drops only, no hard lip (Hydrology.cs:399-440); lakes come from the
  sketch via CarveLakes, not hard sills (WorldGenerator.cs:145-182).
- Plates on: nothing breaks; falls and lakes just stay unrelated to rock.

## 3. Materials and shaders
- Reads: TerrainLook.Strata takes band colour and hardness from lib.Strata and offsets from
  lib.Offsets (unity/Assets/Viewer/TerrainLook.cs:454-490); each vertex bilinearly samples look.Offsets
  into p.Strata (unity/Assets/Game/Terrain.cs:873-882); shader rock type uses RockTypePeriodM.
- GroundLayer ramps use slope, aboveWaterM, forest, altitudeM only (Materials.cs:50-57); the
  deposit lane adds sediment.
- Duplicates: strata colour is a third hardness/kind view by world height; RockBody.Rock never
  reaches colour.
- Plates on: colour bands stay flat in world height across uplifted and folded blocks, so they
  contradict erosion's hard and soft benches (uplift card 3).

## 4. Cliffs.Faces, mesas, buttes, other landforms
- Faces: slope-threshold siting (g >= FaceMinSlope 1.2, FaceMinDropM 45) plus StrataField hardness
  (Cliffs.cs:76-121); store Bed = strata.Offset. Coast cliffs use mid = CoastMidShare*PlateauHeight
  (Cliffs.cs:28-47). No RockMass read, which contradicts docs rock-mass card 4 (faces from hard breaks).
- Features builds new StrataField for the Terrain stage (Features.cs:1211); Undercut (1332, 1370-1371),
  Butte (1251), Tor (1255), Hoodoo (1259), Mines (1267), Cliffs (1273) all take it.
  TorSite, HoodooSite, ButteSite, Butte (W = hardness, Bed = Offset) at Landforms.cs:62-177.
- Mesas.Raise is a sketched post-erosion raise (Mesas.cs:61), sited by Plateau, Cliff, Valley masks
  (Mesas.cs:277); FlattenTableland reads drawn plateau highlands and takes its summit from
  non-plateau Cone discs (Erosion.cs:434-466).
- Plates on: faces appear wherever slope is steep, not at hard breaks; buttes and tors pick soft
  plate rock; FlattenTableland's summit reference comes from discs plates no longer raise.

## 5. Caves and underground stage
- Reads: cave class from GeoFields kind at the mouths (Underground.cs:99-145; GeoFields consumer
  Underground.Tile 106-115: CaveSite, CaveKindWeight, LavaTubeShare). No hardness, depth or
  z_rock limestone check.
- Plates on: GeoFields CoreUplift 0.42 / BeltUplift 0.18 thresholds on normalised s.Uplift
  (GeoFields.cs:78-98) shift with the plate uplift distribution, so karst and granite areas move
  or vanish; limestone caves may sit in plutons.

## 6. Roads, pads, settlements
- Roads: cost ClimbCost 1 + (bend*slope)^2 plus fords, tunnels, bridges (Roads.cs:1102-1127);
  no rock, talus or wetness term.
- Towns: flatness from height range within 150 m (TownFlatM 12) and fertility from GeoFields
  NeedFertile (Towns.cs:430-449; PoiReasons.cs:70-81 NeedStone, NeedOre, NeedFertile).
- Mines: score = strata.Hardness - RangeGap + OreWeight*geo.Ore (Mines.cs:36); RangeGap measures
  distance to drawn Sketch.Ranges (Mines.cs:50-62).
- Objects: placement filter strata.Hardness(i,y)/contrast vs HardnessMin/Max (Objects.cs:927); scree
  and talus objects are biome-density placed with fixed grey materials (content/objects.json:95-107).
- Plates on: RangeGap points at drawn ranges that no longer match mountains (Sketch.cs:760-829
  replaces range polylines with plates.Sample but still generates Ranges and Highlands).

## 7. Vegetation and biomes (GeoFields)
- Reads: GeoFields.KindAt from sketch Volcanoes, Hotspots, Mesas, Plateau, normalised Uplift,
  Valley and facies noise (GeoFields.cs:78-98); SoilM and Fertility from kind plus slope, rain,
  temperature (GeoFields.cs:55-71), not erosion sediment. Consumers: Biomes.Variants rock score
  (Biomes.cs:212-238), Mines, PoiReasons, Towns, Underground, WaterQuery.cs:354 (SeaDistance only).
- GeoFields is built twice: new GeoFields(w) at WorldGenerator.cs:178 without setting w.Geo, so
  GeoFields.Of rebuilds it.
- Regions are authored sketch files only (Biomes.cs:133-155).
- Plates on: same threshold drift as caves; biome rock variants decouple from the rock erosion carved.

## Other old-model assumptions still live with plates on
- Drawn ranges still drive dikes (RockMass.cs:84), tilted beds (115) and plateau caprock; summit and
  range stocks are already skipped (65, 71, 79). Erosion.AddSeaRidges continues drawn ranges into
  the sea, ungated (Erosion.cs:53, 101+). Volcano spine reads drawn ranges and hotspots come from
  SketchHotspots (Volcanoes.cs:112). Scenarios RiverThroughRange and RiverByHighland (Scenarios.cs:33, 47).
- Global PlateauHeight: coast caprock floor CoastCapFloor*PlateauHeight (RockMass.cs:55); cliff
  shores rise to PlateauHeight + steps (Erosion.cs:35-43); coast cliff mid (Cliffs.cs:28-47).
- Coast taper Smoothstep(0,6,coast) (Sketch.cs:826): plate-switch-on lane.
- RockMass.Strongest ignores lithology (RockMass.cs:308-318), unused outside the file.
- Runtime SketchInBackground strips Uplift and Plateau rasters (WorldGenerator.cs:50-51): any
  runtime GeoFields rebuild reading s.Uplift would differ from the bake.

## Ranked cards (at most 8)
Ranked by how much each cuts forced-looking results, duplicates and old-model assumptions
(goal: less forced, more naturally varied; accuracy not required, no realism or coverage tests).
1. One hardness owner for features and surfaces. Forced look: crags, gullies, tors and buttes follow
   flat world-height bands while erosion carved by plate rock. Duplicate StrataField. Owner RockMass
   (kept on GeneratedWorld). Files: WorldGenerator.cs, Features.cs:1211, Cliffs.cs, Landforms.cs,
   Mines.cs, Objects.cs:927, Detail.cs:58-63, NearField.cs:868-968, Materials.cs:761-800. Size M.
2. Retire drawn ranges and highlands as consumers (uplift card 4). Forced look: dikes, tilted beds,
   sea ridges and volcano spines trace a fixed sketch layout that plates no longer raise. Files:
   RockMass.cs:84-142, Erosion.cs:53/101+, 434-466, Mines.cs:50-62, Volcanoes.cs:112,
   Scenarios.cs:33/47, Sketch.cs:760-829. Size M/L.
3. Faces from hard breaks. Forced look: cliffs wherever slope passes 1.2, so every steep slope looks
   alike. Owner Cliffs reading RockMass hardness contrast. Files: Cliffs.cs:76-121. Size M (after 1).
4. Coast cliffs without global PlateauHeight. Forced look: one caprock height round the coast.
   Files: RockMass.cs:55, Erosion.cs:35-43, Cliffs.cs:28-47. Size S/M; after plate-switch-on lands.
5. Strata frame in rock coordinates, one source (uplift card 3). Forced look: colour bands level
   across uplifted and folded blocks. Owner RockMass lithology feeding lib.Offsets. Files:
   Materials.cs:483-510, Detail.cs:30, TerrainLook.cs:454-490, Terrain.cs:873-882, edit Bed. Size M.
6. One rock-kind owner. Three copies disagree (GeoFields.KindAt, RockBody.Rock, Sedimentary(off));
   biome variants and caves drift off the carved rock. New RockMass.Kind(i,h); GeoFields reads it.
   Files: GeoFields.cs:55-98, RockMass.cs, Materials.cs:382-385, NearField.cs:906,
   Underground.cs:99-145. Size M.
7. Landforms and mesas from RockMass. Forced look: Mesas.Raise stamps sketched mesas after erosion;
   tor, hoodoo, butte, undercut sited by height strata. Files: Landforms.cs:62-177,
   Features.cs:1332-1371, Mesas.cs:61/277. Size M.
8. Terrain cost: stability and wetness from hardness, talus and the deposit lane's sediment in the
   same cost as slope, so roads and towns avoid scree and bog naturally; plus build GeoFields once
   (set w.Geo at WorldGenerator.cs:178, S). Files: Roads.cs:1102-1127, Towns.cs:430-449. Size M,
   after deposit lane.

## Coverage
- Faults: partial. FaultBlocks offset strata (Materials.cs:504-510) and plates add thrust steps;
  no fault scarps, offset rivers or fault-line valleys.
- Glaciation: post-erosion edits only, moraines and kettles in cold climate (Glacial.cs:23);
  no glacial erosion (cirques, U-valleys) in Erosion.
- Groundwater and springs: no surface springs; only CaveBrooks Spring ends (CaveBrooks.cs:8, 199)
  and geothermal HotSpring. Groundwater springs planned as U3 (ROADMAP.md:305).
- Sediment to beaches and deltas: not covered. Delta size from discharge (RiverDeltas.cs), beaches
  from the sketch Beach mask; listed in ROADMAP.md:103.
- Ground stability as cost: not covered; roads and towns use slope and height range only.
- Geology continuity across LOD: covered, one sample function and one offsets grid
  (NearField.cs:562, Terrain.cs:873-882); card 2 must keep baked Detail offsets, edit Bed and
  TerrainLook on one source.
