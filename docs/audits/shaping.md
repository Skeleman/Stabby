# Stabby shaping audit (main, read-only), against rule 12-11: landforms from rock placement + erosion

Paths relative to src/Stabby.World. Pipeline: Sketch > SeaOf > InitialHeight > RockMass.Place > Erosion.Run (CarveLakes inside its last step, after that step's river cut) > GradeFlats > Glacial.Raise > Hydrology.Build (deltas, beds) > Quantise; runtime NearField.Sample adds Relief, Detail, Fine, Dunes, river and falls shaping; FeatureEdits add or carve SDF shapes.

## (a) Fights erosion: remove
- NearField.cs:590-594 + Detail.cs:40-57: macro Fbm noise added to final sampled height, amplitude 2 m + 0.12 x local relief (up to 40 m) x reliefScale. It boosts relief after erosion. Natural source: incision and block failure at finer grid scale.
- Relief.cs:121-147 (blended by biome at 42-78, applied at NearField.cs:594): Rugged ridged noise added to final heights. Natural source: joint-controlled incision.
- Relief.cs:121-147: Terrace quantisation (TerraceM 5 m) of final heights. Natural source: bedded strata with differential erosion plus block failure.
- Relief.cs:121-147: Rolling swell (SwellM up to 85 m) added at sample time. Natural source: rock-mass uplift before erosion, not a sample-time term.
- NearField.cs:934 (Fine): rock Fbm noise on final heights over rock. Natural source: weathering of jointed rock.
- Removed 12-18 (GV 427): BlockFailure Rise, extra uplift toward s.Rise near open sea on firm rock that is not beach. Sea cliffs now come from wave notch and block failure retreating into uplifted land (WaveCut 2x).
- Hydrology.cs:780-800 CarveBeds RiverGorgeRise/RiverGorgeSteep: hardness-based bank rise after erosion. It builds gorge walls up instead of letting incision cut them down.
- NearField.cs:640-683 river WallLift/WallSlope: bank walls lifted at sample time. Natural source: channel incision. Moved to (b) 12-15: WallLift/WallSlope only lower ground; the sample-time bank lift (SmoothMax(h, s+Rise)) stands in for a sub-cell channel, because at 256/512 the bank lies inside the river cell. Replace with the river channel process.

## (b) Stands in for a missing process: replace when the process exists
- Removed 12-19 (GV 447): seabed profile noise, AddSeaRidges, SmoothSeabed, DeepenNearShore and OpenMouths. The seabed starts as the shelf profile raised by the uplift field, so plate belts continue as drowned ranges; BlockFailure.Floor cuts sea cells toward wave base at a rate set by hardness, and the cut plus the beach sand budget not kept on the beach settles on the shelf down to wave base. River mouths reach the cut base level by incision.
- Removed 12-19 (GV 445): InitialHeight cliff staircase, the s.Cliff sea receiver base level and diffusion wall, the seabed shelf and foot depth by Cliff/Beach mask, and the uplift cliff cut and taper bypass (CliffDepth). Sea cliffs come from rock hardness (Bluff: firm rock times fetch) and wave planation; the masks only place rock.
- Removed 12-19 (GV 430): InitialHeight beach cap, per-step beachCap clamp and the heap floor at beach grade. Shore planation in BlockFailure.Wave cuts land within ReachM of the sea toward the beach profile by fetch and hardness, and the cut and cleared-heap volume fills shore cells below the profile as sand (docs/design/coast-process.md).
- Erosion.cs:45-49 valley corridor floor clamp (ValleyRun x CorridorGradient). Process: fluvial and glacial incision along weak rock.
- Erosion.cs sea receiver base level = Bluff x h, so streams hang at firm sea cliffs. Process: wave cliff retreat faster than stream incision.
- Erosion.cs Diffuse wall = Bluff x src, so firm sea cliffs block diffusion to the sea. Process: wave undercut and removal of talus.
- Erosion.cs:632-664 CarveLakes: sketch lake basins (level - 1 to 25 m, LakeBasinDepth) are cut inside the run's last step, after that step's river cut and first breach, so a basin is younger than the river load a pool would take whole (PoolSilt.Settle). That step's block passes, walls, exposure, transport, diffusion and creep work on it; nothing is carved after the last erosion process. The level is the lowest land within 22.5 m of the outline (ShoreM). GradeFlats (Erosion.cs:666-673) still lifts cells within 0.05 m of the fill after the run. Process: glacial scour, tectonic basin or landslide damming.
- Sketch.cs:836-841 corridor and lake cuts into the uplift field (CorridorDepth, LakeDepth). Process: rock placement (weak bands, faults) so that erosion finds them.
- Sketch.cs:842-843 coast taper of uplift, cut to a 2-cell ramp 12-18 (the uplift-scaled ramp up to 2.5 km is gone). Process: tectonic margin plus wave erosion (borderline (d)).
- Sketch.cs:226-255 BuildShores/BuildPlateaus Cliff/Beach/Plateau masks. Cliff/Beach only place rock (and gate the coast cliff feature in Cliffs.cs); Plateau drives the valley terms above. Process: rock hardness and strata placement.
- Glacial.cs:57 + 262-274 Stamp: moraine ridge added after erosion. Process: ice flow and till deposition.
- Glacial.cs:68-97 Breach: notches cut through moraines. Process: meltwater incision.
- Glacial.cs:313-341 Dig: kettles, including a bench flattened to the rim at 327-328 and a bowl at 338. Process: melt of buried ice blocks.
- Hydrology.cs:755-812 CarveBeds: bed carve after erosion (wetBed), banks cut or filled with a levee peak, and the bed held below the surface at 811. Process: channel-scale incision, lateral migration and overbank deposition.
- RiverDeltas.cs:142-146 + 226: delta plain target (PlainGrade, IsletRiseM noise islets) overwrites h. Process: deltaic deposition by Sediment.Transport.
- Done (coast card 4, GV 450): NearField coast domain-warp noise replaced by a sub-cell joint cut scaled by rock erodibility.
- NearField.cs:901-956 Fine gully ridged noise. Process: sub-cell fluvial incision.
- NearField.cs:1068 Crag. Process: joint-controlled block failure.
- NearField.cs:1085 Ledge. Process: differential erosion of strata.
- NearField.cs:1001 Outcrop. Process: weathering and regolith stripping (tors).
- NearField.cs:596 + Dunes.cs:26 (Barchan/Linear). Process: aeolian transport and deposition.
- NearField.cs:608-683 river sample: bank Rise and levee, bar lift, BedNoise, rapid boulder noise at 655, bank noise, MouthDepthM, Hold. Process: lateral deposition, boulder lag and mouth scour.
- NearField.cs:769 Gorge, 783 Carve, 867 Pool (plunge bowl, rim lift, talus noise, outlet notch). Process: plunge-pool scour and knickpoint retreat.
- NearField.cs:390 Isles. Process: channel bar deposition.
- Hummock term in Relief.cs:121-147. Process: periglacial or thermokarst (it fights erosion if no such climate applies).
- Landforms.cs:144-178 Butte Add, 208-263 Tor Add, 265-300 Hoodoo Add. Sites are picked by hardness, but the shapes are stamped. Process: differential weathering and erosion at sub-cell scale.
- Mesas.cs:21-51 Lip: carves an overhanging caprock lip at the steepest drop from a flat bench. Process: undercut of soft rock below the caprock.
- SeaStacks.cs:139 Add. Process: wave erosion of headlands.
- SlotCanyons.cs:115 carve + 191 boulders. Process: narrow incision in hard rock.
- Cenotes.cs:65. Process: karst dissolution and roof collapse.
- Features.cs:1713 Arch Add. Process: wave or weathering breach of a fin.
- Objects.cs:803-804 Boulder Add, Objects.cs:151 WolfDen. Process: rockfall and talus.
- RockSlabs.cs:1213 Slabs carve. Process: exfoliation or block failure (borderline (d)).
- CaveBrooks.cs:78 + 308 Sink, and the underground cave carves. Process: karst dissolution.

## (c) Legitimate
- Erosion.cs:392-402 + 524 Breach: pit breaching for drainage (numeric).
- Erosion.cs:482-486 + 237-240 MinLandHeight clamps: numeric safety, but there is no counter.
- Erosion.cs:564-566 FlatGrade fill under 5 cm: numeric.
- Hydrology.cs:230 small depressions filled to spill level: numeric pit fill, no counter.
- Eruptions.cs:257 lava and ash surface: volcanic construction, which is a natural process.
- Volcanoes.cs:398 Crater carve: an eruption landform.
- Overhangs.cs:13-30+ carve: driven by w.UndercutM from the sediment and wave process, so it follows erosion.
- BlockFailure.cs:244 BankWearM: part of the wave process.
- Built: Towns.cs:282 Pad; TownGardens.cs:201 + 259 Pad; GradeSteps.cs:200 Pad; Features.cs:1439 Pad; Features.cs:782 TrailPiece; Terraces.cs (town terraces); Roads, RoadBenches, RoadBridges, EdgeWorks, PadWorks, StairWorks, Works and TownWorks grading (not read in detail); DungeonLayout Vault; Mines Mine.

## (d) Unclear
- Erosion.cs:32 InitialHeight: 25 m Fbm noise plus uplift. This is the initial condition before erosion, probably fine.
- Erosion.cs:177 + 242 SmoothRills: crest and bank spike cut after erosion (RillPasses, SpikeStep). This is a numeric cleanup with no counter, and it fights erosion if it is large.
- Erosion.cs:675-695 DrainPads: fills landmark pads to spill level. This is either built ground or shaping.
- BlockFailure.cs:75-139 Edges: supersampled block-edge resample after erosion that can turn sea cells into land (RockShoreM).
- Discoveries.cs:855, 907 and 913 Spring add and carve.
- Cliffs.cs:11 Place has no callers and looks dead. Only OnContour, Trace and Wet are used, by RockSlabs and CliffChecks.

## Shader and meshing
- No landform displacement or parallax that changes height was found.
- VertexLit.shader:474 shadow-caster skirt lift for flagged LOD stitch vertices; Object.shader:103 object contact bed; TerrainStitch LOD blend; SurfaceNets vertex-fit clamps. These are all rendering or meshing, not landform: (c).
