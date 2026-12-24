# Which tests need a generated world

Every test or merged step that read `TestSeeds` or a whole generated world at generator 482: 160 of them. "Joined since" below the table lists what changed after that. A small authored world is the default; a seed needs a reason. "Goes to" says where each one now runs:

- **sandbox** (42): a small box authored straight as ground and water, without erosion (`Sandbox`, and the boxes in `Mini`).
- **mini** (96): a small world grown from an authored sketch by the real stages (`Mini`). The sketch sets the starting land and rock, never the finished feature.
- **seed** (21): the fact is about what generation makes by itself, or no authored world showed it; the fourth column gives the reason.
- **sweep** (1): the fact is a rate over seeds.

"Authored build s" is the time to build one authored world as far as the test reads it: `ground` stops before any feature, `natural` before towns, roads and objects, no note means everything. Every test of a run shares that build. The range covers the four seeds of a recipe, the best of two or three passes while other jobs ran. `Steps` was redrawn later and timed on the two seeds its tests use.

"Seed route s" is what the test cost before: loading its cached world / building it afresh after a generator change, times the seeds the search walked before it hit. A build adds up the fastest time each stage took in 34 logged runs, 10 s for a whole 256 world; the middle times add up to 65 s.

| Test | Fact | Goes to | Now on, or why it stays | Authored build s | Seed route s |
|---|---|---|---|---|---|
| AreaGrid.StaticLayerFilesEveryTownAnchorUnderItsCell | town anchors sit in the shared index | mini | Main | 4.5-8.5 | 0.5 / 10 |
| AreaGrid.StaticLayerFaultCatchesAMisfiledAnchor | the check sees a misfiled anchor | mini | Main | 4.5-8.5 | 0.5 / 10 |
| BiomeBorder.ColourAndPlacementAgree | border wobble moves colour and scatter alike | mini | Main (ground) | 0.5-0.6 | 0.5 / 2.5 |
| BiomeBorder.VariantsVaryAndSurviveTheWorldFile | variants vary and load back | mini | Main (ground) | 0.5-0.6 | 0.5 / 2.5 |
| BuildMemory.FragilePinsAreTheLateOrOnlyHits | how fragile pins are named | seed | names pins from made-up hits; builds no world | - | - |
| BuildMemory.OutOfMemoryInALoadFailsInsteadOfRebuilding | the cache never rebuilds on low memory | seed | the test is about the shared world cache and its files, not about a feature | - | 0.5 / 10 |
| BuildMemory.Probe | build memory of a real world | seed | measures the memory of a real world, on request only | - | 0.5 / 10 |
| CameraBoom.EditedGroundReadsHeightOncePerSample | height reads per boom sample near edits | sandbox | HotCaves, Steps | 1-2, 0.2-0.3 | 0.5 / 10 |
| CarvedMesh.SkipPathMatchesFullPathInLabyrinthChunks | fast cave mesh equals the full mesh | sandbox | HotCaves | 1-2 | 0.5 / 10 x 20 |
| CarvedMesh.RowSlabsMatchOneSequentialPassInLabyrinthChunks | parallel rows equal one pass | sandbox | HotCaves | 1-2 | 0.5 / 10 x 20 |
| CarvedMesh.FaceSimplifyKeepsOutlineAndClosure | simplified cave mesh stays closed | sandbox | HotCaves | 1-2 | 0.5 / 10 x 20 |
| CarvedMesh.FaceSimplifyLeavesNoBladesOnOverhangs | no slivers on overhangs | mini | DryHills | 1.5-5.5 | 1 / 21 x 12 |
| CarvedMesh.TileBordersMeetOnTheSurfaceWhereAFaceMissesTheBorderPlane | tile seams meet in caves | sandbox | HotCaves | 1-2 | 0.5 / 10 x 20 |
| CarvedMesh.SteepTileBordersStaySmoothWhateverTheEditCount | steep seams stay smooth | sandbox | HotCaves | 1-2 | 0.5 / 10 x 20 |
| CarvedMesh.EditsPickedPerCellMatchTheWholeList | per-cell edit pick equals the whole list | sandbox | HotCaves | 1-2 | 0.5 / 10 x 20 |
| CarvedMesh.CaveRockHasNoJumpBetweenItsBeds | cave rock has no jump between beds | sandbox | HotCaves | 1-2 | 0.5 / 10 x 20 |
| CaveFabric.PlacedCavesTakeTheirRock | caves through several rocks take each one's look | sandbox | HotCaves | 1-2 | 0.5 / 10 x 13 |
| Cave.SeedsGrowEveryClassAndPass | every cave class builds and passes | sandbox | ColdCaves, Halls | 1.5-2.5, 1.5-3.5 | 1.5 / 30 x 4 |
| Cave.LabyrinthDarkensAwayFromMouths | light falls off from the mouths | sandbox | HotCaves | 1-2 | 1 / 21 x 3 |
| Cave.HallsBuildAtFullSize | halls and bridged halls build at the game cell size | sandbox | Halls | 1.5-3.5 | 2.5 / 65 x 2 |
| Cave.HallWallNormalsFollowTheField | hall normals follow the field | sandbox | Hall | 0.7 | - |
| Cave.TunnelsAreNarrowFineAndVaried | tunnels vary in width | sandbox | HotCaves | 1-2 | 1 / 21 x 4 |
| Cave.PinchedTunnelIsTooNarrow | the check sees a pinched tunnel | sandbox | Tunnels | 0.4 | - |
| Cave.FilledTunnelLeavesChambersUnreachable | the check sees a blocked tunnel | sandbox | Tunnels | 0.4 | - |
| Cave.BridgeSunkInRockFails | the check sees a sunken bridge | sandbox | Hall | 0.7 | - |
| Cave.CaveFallsDropIntoTheirShaftPools | falls end in a pool; at most a third of brooks fall | sandbox | Halls | 1.5-3.5 | 1 / 21 x 4 |
| Cave.ChamberPoolsSitInTheirCarveAndHallsHoldTheLargest | pools stay in their carve, halls hold the largest | sandbox | Halls | 1.5-3.5 | 1.5 / 30 x 4 |
| Cave.CavePoolKeepsItsWaterAroundAColumnAtItsCentre | a centre column leaves the pool wet | sandbox | Halls | 1.5-3.5 | 1 / 21 x 12 |
| Cave.LargeDripstoneIsCaveRockOnlyWhereRockDissolves | large dripstone only in soluble rock | sandbox | Halls | 1.5-3.5 | 1 / 21 x 4 |
| Cave.CaveObjectsAreCommonAndPass | how common cave objects are | sandbox | Halls | 1.5-3.5 | 1 / 21 x 4 |
| Cave.CaveLightsAreSporadicAndPass | how common cave lights are | sandbox | HotCaves | 1-2 | 1 / 21 x 4 |
| Cave.CaveObjectsMatchAcrossRuns | cave objects are deterministic | sandbox | Tunnels | 0.4 | - |
| Cave.StalagmiteInAPassageFails | the check sees a blocked passage | sandbox | Halls | 1.5-3.5 | 1 / 21 x 3 |
| Cave.LowStalactiteFails | the check sees a low stalactite | sandbox | Tunnels | 0.4 | - |
| Cave.CaveObjectsOffTheirRockLeaveNoStamp | an object off its rock is caught | sandbox | Halls | 1.5-3.5 | 1 / 21 x 3 |
| Cave.FloatingStalactiteFails | the check sees a floating stalactite | sandbox | Tunnels | 0.4 | - |
| Cave.IceCavesFormOnlyInColdGroundWithIcicles | ice caves are cold and hold icicles | sandbox | ColdCaves | 1.5-2.5 | 1 / 21 x 4 |
| Cave.ObsidianCavesFormInHotDryGroundWithLavaPools | obsidian caves are hot, dry, lit by lava | sandbox | HotCaves | 1-2 | 1 / 21 x 12 |
| Cave.CrystalCavesCarveFacetedCellsLinedWithCrystals | crystal cells are faceted and lined | sandbox | Tunnels | 0.4 | - |
| Cave.CrystalOffItsRockOrOutsideItsCellFails | the check sees a stray crystal | sandbox | Tunnels | 0.4 | - |
| CoatContrast.NeighbouringFamiliesContrast | neighbouring coats differ | mini | Main (ground) | 0.5-0.6 | 0.5 / 2.5 |
| CoatContrast.FlagsLookalikeNeighbours | the check sees lookalike coats | mini | Main (ground) | 0.5-0.6 | 0.5 / 2.5 |
| Creature.SharedPartSpeciesSpawnInTheirBiomesOnSomeSeed | ten species spawn in their biomes | mini | Cold, Dry, Main, Vents | 1.5-2, 2-2.5, 4.5-8.5, 3-3.5 | 0.5 / 10 x 24 |
| DensityBudget.DoubleDensityDoublesScatterAndBarelyMovesStructures | density scales scatter, not structures | seed | the limits are objects per hectare over a generated biome mix; an authored mix would set the number | - | 0.5 / 10 |
| Discovery.EveryLandmarkMeetsTheSharedBoundaryRules | sites keep the shared boundary rules | mini | Isle | 1.5-2 | 0.5 / 10 |
| Discovery.FeaturePassSitesStayValid | sites stay valid on final edits; every kind appears | mini | Dry, DryHills, Isle, Main, Vents | 2-2.5, 1.5-5.5, 1.5-2, 4.5-8.5, 3-3.5 | 0.5 / 10 x 43 |
| Discovery.BuiltSitesMatchBetweenTheFeaturePassAndTheFinalField | built sites equal in both passes | mini | Main | 4.5-8.5 | 0.5 / 10 x 13 |
| Discovery.StoneRingsAppearAndReachTheirChunks | rings seat level and reach their chunks | mini | Isle | 1.5-2 | 0.5 / 10 |
| Discovery.CampsitesAppearByForestsAndRiversAwayFromRings | camps by woods and rivers | mini | Isle | 1.5-2 | 0.5 / 10 |
| Discovery.ShrinesAppearBesideRoads | shrines stand beside roads | mini | Main | 4.5-8.5 | 0.5 / 10 |
| Discovery.WolfDensLeanOnBoulders | dens lean on a boulder | mini | Isle | 1.5-2 | 0.5 / 10 |
| Discovery.OverlooksAppearOnOpenRims | overlooks sit on open rims | mini | DryHills, Fords | 1.5-5.5, 6.5-9 | 0.5 / 10 x 14 |
| Discovery.LoneInnsStandOnRoadShouldersFarFromTowns | inns sit on road shoulders far from towns | mini | Main | 4.5-8.5 | 0.5 / 10 x 26 |
| Discovery.MonumentsStandLevelOnHighGround | monuments stand level on high ground | mini | Main | 4.5-8.5 | 0.5 / 10 x 13 |
| Discovery.GreatMushroomsCrownDampForestMounds | great mushrooms crown damp mounds | mini | Isle, Flat | 1.5-2, 0.2 | 0.5 / 10 x 13 |
| Discovery.LodestonesCrownDryHighGround | lodestones crown dry high ground | mini | Isle, Flat | 1.5-2, 0.2 | 0.5 / 10 x 13 |
| Discovery.BurntCampsSitDryOpenWoodsAwayFromRivers | burnt camps in dry open woods | mini | Isle, Flat | 1.5-2, 0.2 | 0.5 / 10 x 13 |
| Discovery.PetrifiedForestsLieOnDryOpenGround | petrified forests on dry open ground | mini | Dry, Flat | 2-2.5, 0.2 | 0.5 / 10 x 28 |
| Discovery.EruptedRockAtTheSurfaceWearsItsOwnGround | fresh lava and ash wear their own ground | mini | Isle (ground), Vents (ground) | 0.5-0.6, 1 | 0.5 / 10 x 6 |
| Discovery.PlantsWaitForEruptedGroundToSettle | plants wait on young lava | mini | Isle (ground), Vents (ground) | 0.5-0.6, 1 | 0.5 / 10 x 6 |
| Discovery.VolcanoHoldsACraterPoolBelowItsRim | a crater pool sits below its rim | mini | Vents | 3-3.5 | 0.5 / 10 x 6 |
| Discovery.ShipwrecksLieOnSeaShores | wrecks lie on sea shores | mini | Main, Vents | 4.5-8.5, 3-3.5 | 0.5 / 10 x 43 |
| Discovery.WatchtowersStandOnHighGround | watchtowers stand on high ground | mini | Isle | 1.5-2 | 0.5 / 10 x 13 |
| Discovery.SunkenTemplesStepDownIntoLakes | temples step into a lake | sandbox | Basin | 0.2 | 2.5 / 65 x 1 |
| Discovery.FumaroleFieldsSitOnHotspotGround | fumaroles sit on hot ground | mini | Hotspot, Vents | 0.4, 3-3.5 | 0.5 / 10 x 24 |
| Discovery.SaltTowersStandOnDryBasinFloors | salt towers on dry basin floors | mini | Dry | 2-2.5 | 0.5 / 10 x 13 |
| Discovery.BonesLieOnSteadyDryGround | bones lie on steady dry ground | mini | Dry | 2-2.5 | 0.5 / 10 x 13 |
| Discovery.HotSpringsSitInHotspots | springs sit on hot ground | mini | Vents | 3-3.5 | 0.5 / 10 |
| Discovery.GeysersAndMudPotsSitOnSteadyGround | vents sit on steady hot ground | mini | Vents | 3-3.5 | 0.5 / 10 x 35 |
| Discovery.BogPoolsSitShallowInWetland | bog pools are shallow, in wetland | mini | Main | 4.5-8.5 | 0.5 / 10 x 13 |
| Discovery.OasesHoldWaterAmongPalms | an oasis holds water among palms | mini | Dry | 2-2.5 | 0.5 / 10 x 6 |
| Discovery.PoolShoresWanderAndHoldTheirWater | pool shores wander and hold | mini | Main | 4.5-8.5 | 0.5 / 10 |
| Discovery.VentPoolsHoldWaterAtTheGameCell | vent pools hold water at the game cell size | sandbox | Hotspot | 0.4 | 2.5 / 65 |
| Discovery.QuicksandPatchesSitOnWetSand | quicksand on wet sand | mini | Dry | 2-2.5 | 0.5 / 10 x 2 |
| Discovery.LoadedWorldPlacesTheSameDiscoveries | a loaded world places the same sites | seed | a loaded world rebuilds its sketch from the seed, so an authored sketch cannot be loaded back | - | 0.5 / 10 |
| DungeonLink.RebuiltFieldKeepsLinkEdits | dungeon to cave links survive a rebuild | mini | Vents | 3-3.5 | 0.5 / 10 |
| DungeonLink.LinksJoinDungeonsToWalkableDarkCaves | links join dungeons to dark caves | mini | Vents | 3-3.5 | 0.5 / 10 |
| DungeonLink.SurfacedOrStrayLinksAreCaught | the check sees a bad link | mini | Vents | 3-3.5 | 0.5 / 10 |
| FineGrid.FourKCellsPlaceFeaturesOnTheGrid | features sit on the grid at 5.6 m cells | seed | asks what the generator places at 5.6 m cells | - | 0.5 / 10 |
| Foliage.UndergrowthPlacesInItsBiomes | undergrowth places in its biomes | mini | Main | 4.5-8.5 | 0.5 / 10 |
| GeoFields.GeoFieldsAreDeterministicAndHoldEveryRockKind | a world holds every rock kind | mini | Main (ground) | 0.5-0.6 | 0.5 / 2.5 |
| WallDetail.WallDetailFollowsRockAndWater | wall detail follows rock and water | mini | Main (ground) | 0.5-0.6 | 0.5 / 2.5 |
| CaveRock.CavesFavourLimestoneAndBasaltAndAvoidShale | cave rate per rock over 24 seeds | sweep | a rate over 24 seeds | - | 1 / 11 |
| PlantSoil.ForestZonesFollowRockAndFloodplains | forest zones follow rock and floodplain | mini | Main (ground) | 0.5-0.6 | 0.5 / 2.5 |
| GroundBake.PlayLoadRunsNoGenerationStage | loading runs no generation | seed | the bake and the packed objects belong to a saved seed world; a loaded world rebuilds its sketch from the seed, so an authored sketch cannot be loaded back | - | 0.5 / 10 |
| GroundBake.StoredGroundMatchesTheLiveStage | baked ground equals live ground | seed | the bake and the packed objects belong to a saved seed world; a loaded world rebuilds its sketch from the seed, so an authored sketch cannot be loaded back | - | 0.5 / 10 |
| GroundBake.AdoptedCachesPlaceTheSameObjects | baked caches place the same objects | seed | the bake and the packed objects belong to a saved seed world; a loaded world rebuilds its sketch from the seed, so an authored sketch cannot be loaded back | - | 0.5 / 10 |
| GroundBake.CorruptPackedChunkFallsBackToLivePlacement | a corrupt chunk falls back | seed | the bake and the packed objects belong to a saved seed world; a loaded world rebuilds its sketch from the seed, so an authored sketch cannot be loaded back | - | 0.5 / 10 |
| GroundBake.CorruptChunksOrGroundAreRejected | corrupt bakes are refused | seed | the bake and the packed objects belong to a saved seed world; a loaded world rebuilds its sketch from the seed, so an authored sketch cannot be loaded back | - | 0.5 / 10 |
| GroundBake.LoadedWorldReadyToPlaceMatchesTheHost | a loaded world matches the host | seed | the bake and the packed objects belong to a saved seed world; a loaded world rebuilds its sketch from the seed, so an authored sketch cannot be loaded back | - | 0.5 / 10 |
| Household.EveryTownHomeHoldsOneConsistentHousehold | households are consistent | mini | Main | 4.5-8.5 | 0.5 / 10 |
| Household.HouseholdsCarryCultureNamesAndOwnedJobs | households have names and jobs | mini | Main | 4.5-8.5 | 0.5 / 10 |
| Inn.InnsPlaceLevelInTheTestWorld | town inns stand level | mini | Main | 4.5-8.5 | 0.5 / 10 |
| LoneAnchor.LoneKindsHoldUniqueAnchorsThatDecodeToTheirDefinition | lone anchors are unique | mini | Fords, Main | 6.5-9, 4.5-8.5 | 0.5 / 10 x 26 |
| Mine.MinesAreWalkableGridAlignedAndTimbered | mines are walkable | mini | Main | 4.5-8.5 | 0.5 / 10 |
| Mine.NpcSitesStandClearInMines | mine work sites stand clear | mini | Main | 4.5-8.5 | 0.5 / 10 |
| NaturalObject.LargeBouldersBecomeSolidEditsAndSmallOnesStayObjects | large boulders are edits | mini | Main (natural) | 1.5-2 | 0.5 / 6 |
| NaturalObject.FallBouldersLieBelowTheirFallsAndThinTheScatter | boulders lie below falls | mini | DryHills (natural) | 1-5 | 0.5 / 6 |
| ObjectRegion.RegionsHoldTheirChunkColumnsAndCollideOnlyWhileResident | regions collide only while resident | mini | Main | 4.5-8.5 | 0.5 / 10 |
| Object.ObjectPlacementIsDeterministicAndVaried | one world places every scatter kind | mini | Dry | 2-2.5 | 0.5 / 10 x 6 |
| Object.TorsAndHoodoosStandAsSolidAdds | tors and hoodoos are solid adds | mini | Isle | 1.5-2 | 0.5 / 2.7 |
| Object.TorBasesSitWholeOnGroundAndAPieceOverASlopeFails | tor bases sit whole | mini | Isle | 1.5-2 | 0.5 / 2.7 |
| Object.ButtesStandAsFlatToppedSolidOnDryAridGround | buttes are flat-topped, on dry ground | mini | Vents | 3-3.5 | 1.5 / 30 x 7 |
| Object.SeaStacksStandInSeaAcrossSeaLevelWithAnOpenArch | stacks cross sea level; an arch is open | mini | Isle | 1.5-2 | 0.5 / 2.7 |
| Object.CenotesDropToWalkablePools | cenotes drop to walkable pools | seed | two to four cenotes is a rule for worlds of 1024 cells or more; a smaller world asks for one | - | 1.5 / 30 x 2 |
| Object.SlotCanyonsWalkFromMouthToHead | slot canyons are walkable | mini | Dry | 2-2.5 | 0.5 / 10 x 28 |
| Object.TalusGathersAtCliffFeetAndDryOrWetLandStaysSparse | talus rate at cliff feet | mini | DryHills | 1.5-5.5 | 0.5 / 10 |
| Object.RiverBanksGrowReedsBarsDriftAndWetStones | banks grow each bank kind | mini | Main | 4.5-8.5 | 0.5 / 10 |
| OutputPin.DefaultWorldMatchesPinnedFingerprint | generated output is unchanged | seed | pins the output of a seed | - | 0.5 / 10 |
| PadWork.FillEdgesAreWalledAndTheCheckFailsWithoutWalls | filled pads are walled | mini | Main | 4.5-8.5 | 0.5 / 10 |
| PadWork.PlotWithoutABuildingGetsTheSameEdges | empty plots get the same edges | mini | Main | 4.5-8.5 | 0.5 / 10 |
| People.TownsGetOneCapitalOnePrimaryPerPeopleAndMixes | peoples spread over a world's towns | mini | Main | 4.5-8.5 | 0.5 / 10 |
| Road.RoadsLinkTownsAndPassTheCheck | roads link a world's towns | mini | Main | 4.5-8.5 | 0.5 / 10 |
| Road.RoadsAreDeterministicAndMatchThePlacedWorld | roads are deterministic | mini | Main | 4.5-8.5 | 0.5 / 10 |
| Road.RoadChunkFilterKeepsEveryObjectOnARoadAndOnlyRealObjects | the road filter drops no object | mini | Main | 4.5-8.5 | 0.5 / 10 |
| Road.BridgesRefuseDryAndOverlongSpans | dry and long spans are refused | mini | Main | 4.5-8.5 | 0.5 / 10 |
| Road.BridgesStandAtLeastTheSpacingApartUnlessTheyShareACrossing | bridges keep their spacing | mini | Main | 4.5-8.5 | 0.5 / 10 |
| Road.SteepPathsGetGradeStepsWithinRiseAndSpacingLimits | steep paths get steps | mini | Main | 4.5-8.5 | 0.5 / 10 |
| Road.RoadTunnelsAreWalkableAndMeetTheirRoads | road tunnels are walkable | seed | a road bores only where the router picks towns across a ridge; ten authored ridges gave no tunnel | - | 1.5 / 30 x 3 |
| Scenario.ScenarioHolds | authored scenarios hold | seed | already reads authored scenario sketches | - | 0.5 / 10 |
| Slab.PlacedSlabsPassTheirCheck | placed slabs pass the check | sandbox | HotCaves | 1-2 | 1 / 21 x 1 |
| Slab.PlacedSlabsMeshTheSameOnEveryPath | slab mesh is equal on both paths | sandbox | HotCaves | 1-2 | 1 / 21 x 1 |
| Slab.FallenBlocksRestAtTheFoot | fallen blocks lie at the foot | sandbox | HotCaves | 1-2 | 1 / 21 x 1 |
| Slab.NoRockHangsLooseBetweenTheCuts | no loose rock between cuts | sandbox | HotCaves | 1-2 | 1 / 21 x 1 |
| Slab.SlabsKeepTheOverhangsACaveWasCheckedWith | slabs keep a cave's overhang | sandbox | HotCaves | 1-2 | 1 / 21 x 1 |
| Stair.SteppedSegmentsGetTreadsThatSitOnTheGround | treads sit on the ground | sandbox | Steps | 0.2-0.3 | - |
| Stair.StairWallsRunUnbrokenAlongDeepSidesAndNeverFloat | stair walls run unbroken | sandbox | Steps | 0.2-0.3 | 0.5 / 10 x 13 |
| Structure.PlacedStructuresSitLevelOnTheirSeats | structures sit level | mini | Main | 4.5-8.5 | 0.5 / 10 |
| TestWorlds.MiniWorldsHoldCavesRiversTownsInnsDungeonsAndMines | one world holds every stage's output | mini | HotCaves, Main | 1-2, 4.5-8.5 | 0.5 / 10 x 28 |
| TestWorlds.CachedWorldsMatchFresh | the cache equals a fresh build | seed | the test is about the shared world cache and its files, not about a feature | - | 0.5 / 10 |
| TestWorlds.RockStageOnFreshWorldMatchesGroundCacheLoad | the rock cache equals a fresh build | seed | the test is about the shared world cache and its files, not about a feature | - | 0.5 / 10 |
| TestWorlds.PlacedWorldsMatchFresh | the placed cache equals a fresh build | seed | the test is about the shared world cache and its files, not about a feature | - | 0.5 / 10 |
| TollHouse.RiverTownBridgesGetATollHouseBesideTheRoad | a town bridge gets a toll house | mini | Fords | 6.5-9 | 0.5 / 10 x 20 |
| Town.TownsPlaceTheirSitesAndPassTheCheck | a world raises its towns | mini | Main | 4.5-8.5 | 0.5 / 10 |
| Town.EachTownRaisesOneLandmarkOnHighCentralCivicGround | one landmark per town, high and central | mini | Fords, Main | 6.5-9, 4.5-8.5 | 0.5 / 10 |
| Town.MinesRaiseSiteQualityAndTownsRecordTheirResource | a mine raises a poor site | mini | Main | 4.5-8.5 | 0.5 / 10 x 13 |
| Town.HighGroundAndFertileSoilBecomeTownReasons | sites are chosen for height and soil | mini | Main | 4.5-8.5 | 0.5 / 10 x 13 |
| Town.DistrictsFollowTheLand | civic buildings follow the land | mini | Fords | 6.5-9 | 0.5 / 10 x 26 |
| Town.CraftQuarterTakesTheSmithyAndAWedgeOfPlots | the craft quarter takes a wedge | mini | Main | 4.5-8.5 | 0.5 / 10 x 13 |
| Town.HarbourQuarterTakesTheWaterSide | a harbour takes the water side | mini | Main | 4.5-8.5 | 0.5 / 10 x 35 |
| Town.HillsideHousesStandInRows | hillside houses stand in rows | mini | Fords, Main | 6.5-9, 4.5-8.5 | 0.5 / 10 x 13 |
| Town.RoadStepsAreNotLevelPlots | road steps are no plots | mini | Main | 4.5-8.5 | - |
| Town.TownObjectsHoldAnchorsThatResolveToTheirChunk | town anchors resolve to their chunk | mini | Main | 4.5-8.5 | 0.5 / 10 |
| TownWorks.RiverTownsGetAMillAndCoastTownsAQuay | river towns get a mill, coast towns a quay | mini | Main | 4.5-8.5 | 0.5 / 10 x 13 |
| TownWorks.DryFarmTownsGetAWindmillAndAdobeTownsAGin | farm towns get a windmill, dry ones a gin | sandbox | DryFarm, Farm | 0.1-0.2 | 0.5 / 10 x 13 |
| WaterBlock.FeatureIndexAnswersEveryCellLikeTheGrids | the water index equals the grids | mini | Main (ground) | 0.5-0.6 | 0.5 / 2.5 |
| WaterQuery.SamplesEachLiquidKind | each liquid answers as itself | mini | Halls, Main | 1.5-3.5, 4.5-8.5 | 0.5 / 10 x 13 |
| WaterQuery.SeaMouthsMarkThePlumeAndHideTheSeaUnderTheRibbon | river mouths mark a plume | mini | Isle (ground) | 0.5-0.6 | 0.5 / 2.5 |
| Weathering.WeatherCodesDecodeAndSeaIsSalt | weather codes decode, shores are salt | mini | Main | 4.5-8.5 | 0.5 / 10 |
| WorldFile.BakedWorldLoadsBackStable | a world loads back unchanged | mini | Cold (ground) | 0.4-0.5 | 0.5 / 10 x 13 |
| WorldFile.OverhangsSurviveTheFile | overhangs load back | mini | DryHills | 1.5-5.5 | 1 / 21 x 12 |
| WorldGuard.SharedWorldsAreUnchanged | no test writes to a shared world | seed | the test is about the shared world cache and its files, not about a feature | - | 0.5 / 2.5 |
| WorldGuard.PlantedWriteIsCaught | the guard sees a write | seed | the test is about the shared world cache and its files, not about a feature | - | 0.5 / 10 |
| World.DryHillsPlaceOverhangsAndCaves | overhangs, rim lips and caves place and pass every check | mini | DryHills | 1.5-5.5 | 1 / 21 x 12 |
| World.MiniTerrainRaisesMorainesDeltasAndRainShadows | deltas, rain shadows, moraines | mini | Coast (ground), Cold (ground), Isle (ground) | 0.5-0.6, 0.4-0.5 | 0.5 / 10 x 26 |
| World.SplitFallsKeepOrderedLipRunsInsideTheirSheet | split falls keep lip order | mini | Isle (ground) | 0.5-0.6 | 0.5 / 10 x 43 |
| World.WorldsHaveRiversLakesAndMountains | a world has rivers, lakes, mountains | mini | Main (ground) | 0.5-0.6 | 0.5 / 2.5 |
| World.GeologyContentMatchesSchema | geology content is used as authored | mini | Main (ground) | 0.5-0.6 | 0.5 / 2.5 |
| World.StrataBandsFollowThickness | strata follow thickness | mini | Main (ground) | 0.5-0.6 | 0.5 / 2.5 |

Three tests came to main after this survey: `EditGrid.AHoodooNeckHoldsAMeshNodeAtEveryStepItIsDrawnAt` runs on `Dry`, `FineGrid.TheWidestButteFitsAFeatureTile` and `SurfaceNets.NearMeshFollowsJointedRock` on a `Sandbox`.

## Joined since, 2026-12-23

The slowest tests of the table were joined, moved to a smaller world, or dropped where a sweep check asks the same.

| Rows above | Now in |
|---|---|
| the 23 `Discovery` rows about one kind each (`StoneRings...` to `QuicksandPatches...`) | `Discovery.FeaturePassDiscoveriesStayValidOnTheFinalEdits`: every kind stands on at least one shared small world, and every site passes the sweep's own check. `Discovery.EveryLandmarkMeetsTheSharedBoundaryRules` reads their shapes. What only a test knew is now in `DiscoveryChecks`, so the sweeps ask it as well: the depth of bogs and quicksand, a shrine that faces its road, where fallen and ancient trees stand, and vent pools away from rivers |
| `Cave.HallsBuildAtFullSize` | `Cave.SeedsGrowEveryClassAndPass` |
| the three `DungeonLink` rows on worlds | `DungeonLink.LinksStayDarkAndSurfacedOrStrayOnesAreCaught` |
| `World.DryHillsPlaceOverhangsAndCaves` | `World.DryHillsGrowRimLipsOverhangsAndCaves` |
| `TestWorlds.RockStageOnFreshWorldMatchesGroundCacheLoad` | `TestWorlds.CachedWorldsMatchFresh`, on seed 13 at 128 cells |
| `GroundBake.LoadedWorldReadyToPlaceMatchesTheHost`, `Discovery.LoadedWorldPlacesTheSameDiscoveries` | `Discovery.LoadedWorldPlacesTheSameEditsAndDiscoveries`, on `Seeded` |
| `LoneAnchor.LoneKindsHoldUniqueAnchorsThatDecodeToTheirDefinition` | the sweep's object id and anchor checks, and `Town.TownObjectsHoldAnchorsThatResolveToTheirChunk` |
| `CaveRock.CavesFavourLimestoneAndBasaltAndAvoidShale` | the same test, on three `Sandbox.Mounds` boxes with strips of limestone, shale and basalt; it takes 4 s, so it runs with the normal tests |

These stayed but left their seeds: the other `GroundBake` rows run on a 1440 m box with a hill town beside bogs, `DensityBudget.DoubleDensityDoublesScatterAndBarelyMovesStructures` on `Dry`, `Object.CenotesDropToWalkablePools` on `Main`, `Vents` and, for the rule of two to four cenotes, two flat boxes of 1024 cells, and `Road.RoadTunnelsAreWalkableAndMeetTheirRoads` on `Ridge`.

`FineGrid.FourKCellsPlaceFeaturesOnTheGrid` followed on 12-23. Its two seeds at 256 cells of 5.6 m had come to hold no arch and no cave, so the two faults it was written for passed it again: a feature tile counted in cells, and a missing arch limit. It now generates two `Fine` islands and checks their ground, and places rock on boxes at the same cell size: `Sandbox.Inlet`, and `Sandbox.Uplands` with narrow gorges and hillsides for caves and mines. It asks for an arch, a cave, a tor, a mine, a butte, a cenote and a sea stack, each inside its tile. Both faults, put back, fail it.

The merge check now builds these from a seed's own sketch: seed 13 at 256 cells (ground only), at 128 and at 64, and `Seeded`.

## Tests that needed a whole 2048 world

`Cave.HallsBuildAtFullSize`, `Discovery.SunkenTemplesStepDownIntoLakes` and `Discovery.VentPoolsHoldWaterAtTheGameCell` (it was `VentPoolsHoldWaterOnSeed2At2048`) moved first, all to boxes at the game cell size. `Discovery.FumaroleFieldsSitOnHotspotGround` was pinned at 256, not 2048. No feature test reads a 2048 world any more.

## The small worlds

The first eight go through erosion, climate and water. The boxes from `Basin` down are authored ground at the game cell size; they skip erosion and climate and get even rain.

| World | What is drawn | Cells | Cell m | Tests | Ground s | Natural s | Placed s |
|---|---|---|---|---|---|---|---|
| Main | island with a ridge, one lake, a cliff shore, a beach, a steppe patch and eight town marks | 96 | 90 | 55 | 0.5-0.6 | 1.5-2 | 4.5-8.5 |
| Fords | the ground of `Coast` with four town marks | 96 | 90 | 6 | 0.5-1 | 2-3 | 6.5-9 |
| Coast | two valleys that run down to a shallow coast; 1500 mm of rain | 96 | 90 | 1 | 0.5-0.6 | 2-2.5 | 2.5-3 |
| Isle | domed island with one hotspot and a cliff shore | 96 | 90 | 17 | 0.5-0.6 | 1-1.5 | 1.5-2 |
| Vents | low steppe island with four hotspots | 128 | 90 | 13 | 1 | 2-2.5 | 3-3.5 |
| Dry | low desert island; 200 mm of rain | 96 | 90 | 9 | 0.5-0.7 | 1.5-2 | 2-2.5 |
| Cold | low island; 3 C at sea level | 96 | 90 | 3 | 0.4-0.5 | 1-1.5 | 1.5-2 |
| DryHills | domed island, every cave tile tried; 450 mm, 25 C | 128 | 45 | 8 | 0.9-1.5 | 1-5 | 1.5-5.5 |
| Basin | a walled lake basin with one outlet | 64 | 11.25 | 1 | <0.1 | 0.1 | 0.2 |
| Halls | sixteen mounds, hall caves only | 128 | 11.25 | 10 | <0.1 | 1.5-3.5 | 1.5-3.5 |
| HotCaves | sixteen steppe mounds, any cave; 450 mm, 25 C | 128 | 11.25 | 19 | <0.1 | 1-2 | 1-2 |
| ColdCaves | sixteen tundra mounds, any cave; 1200 mm, -4 C | 128 | 11.25 | 2 | <0.1-0.1 | 1-2 | 1.5-2.5 |
| Hotspot | low steppe hills with one hotspot | 256 | 11.25 | 2 | <0.1-0.1 | 0.2 | 0.4 |
| Steps | one town mark on a slope that falls 0.30 along its lane and 0.12 across it, with a pond in one corner | 24 | 11.25 | 3 | <0.1 | 0.1 | 0.2-0.3 |
| Farm | one town mark on flat forest ground beside a pond | 48 | 11.25 | 1 | <0.1 | <0.1-0.1 | 0.1-0.2 |
| DryFarm | the same on steppe | 48 | 11.25 | 1 | <0.1 | <0.1-0.1 | 0.1-0.2 |
| Ridge | a 50 m ridge between two flat valleys, each with a town mark, a pond and a sea corner | 160 | 11.25 | 1 | <0.1 | 0.1 | 0.3-0.6 |
| Seeded | the land its own seed draws, so a saved copy can be loaded back | 96 | 90 | 1 | | | |
| Fine | domed island at 4K's cell size; 1500 mm of rain | 128 | 5.6 | 1 | 1-1.5 | | |

"Tests" counts the rows of the survey; `Ridge`, `Seeded` and `Fine` came later. Two seeds of each recipe are shared by the run, and a search tries up to four, so one unlucky seed does not fail a test. There is no pin file for them. The search held 63 seed pins, and three open generation branches each had to move 15 or 16 of them. None is left. The merge check read 25 different generated worlds before.

## Where the authored world is not cheaper

- A cached 256 world loads in 0.5 s, less than any of the first eight takes to place. So a run without a generator change gains little. The 708 tests of the merge check took 195 and 156 s before, 133 and 150 s after, with other jobs running. After a generator change they took 499 s before and 267 s after, because five generated worlds are built instead of 25. The search for moved pins came on top of that; it has none left to look for. The worlds they keep on disk shrank from 3.6 GB to 0.7 GB.
- `Object.TorsAndHoodoosStandAsSolidAdds`, `Object.TorBasesSitWholeOnGroundAndAPieceOverASlopeFails` and `Object.SeaStacksStandInSeaAcrossSeaLevelWithAnOpenArch` read rock shapes only. A 256 world reaches that stage in 2.7 s, a little more than `Isle` takes to place. Other tests build `Isle` anyway, so these three add nothing.

## The tightenings, splits and hypotheses of the coupling audit

- All 13 Wants of its section 2.1 are gone with their pins, because their tests moved: ShrineAndMarket, MineTown, LavaCave, CaveDripstone, CaveChamber, HallPool, Volcano, RiverDeltas, HighPeaks, Slabs, PoolAndBrook, Oasis and EveryKind. So no Want was tightened. Eight of the moved tests look through the four seeds of their recipe for the stricter condition that the audit asked for. LavaCave and EveryKind look for the old condition and assert the rest. CaveDripstone, CaveChamber and HallPool assert on all four seeds together.
- Both splits of section 2.2 are in. `Discovery.FeaturePassSitesStayValid`, a step of `FeaturePassDiscoveriesStayValidOnTheFinalEdits`, and `Creature.SharedPartSpeciesSpawnInTheirBiomesOnSomeSeed` name the kind or the species that is missing.
- OldLava and CaveLabyrinth: 28 small worlds showed no case where the Want holds and the test fails. In the three worlds with old lava only, the lava carries at least 0.92 of its trees, and the test asks for 0.6. All 15 labyrinths reach at least 231 m in, and the test asks for no more than 28 m. That is no proof. Both Wants are gone as well.

## What notices when real worlds lose a feature

The daily sweep prints the features its seeds hold and warns of each one that no seed holds. It never fails for that. Cave bridge, crossroads town, hall cave, hall pool and sunken temple need a larger world than the daily builds, so nothing notices if real worlds stop making those five.

## Other seeds

A generator change reshuffles what a seed grows, much like building every small world from other seeds. So the 182 cases on authored worlds also ran on seeds 5-8 and 9-12 in place of 1-4.

- Seeds 1-4: all 182 pass.
- Seeds 5-8: 181 pass. `Town.TownsAreDeterministicAcrossFields` fails.
- Seeds 9-12: 180 pass. The same test fails, and so does `CarvedMesh.SteepTileBordersStaySmoothWhateverTheEditCount`, on a mesh fault listed below.

In the first version of the move, 21 failed on seeds 5-8 and 6 on seeds 9-12, because their worlds held too few of the feature.

`Town.TownsAreDeterministicAcrossFields` asked for a town in each of eight boxes, but 3 of 24 flat boxes and 1 of 24 boxes on 8 degrees grow none, so about every second generator change would have failed it. It now asks for a town in the eight boxes together.

A test may pool the seeds of two recipes that other tests build anyway: that costs little and makes a miss rare. The town, discovery and landmark tests do. Layouts that did not make a rare feature more common, so nobody need try them again: a shore box of 1440 m or 2880 m for the castaway wreck, wider hotspots or four of them in the `Hotspot` box, and a cave chance of 1 on the mainland.

## What this turned up in the generator

Only the first is fixed.

- Cave streams, fixed in generator 488: in the hot dry mounds, seed 2 failed `WorldChecks.CheckCaveBrookBanks`. The rule asks that 90 % of all stream beds in a world lie below their water, and 47 of 53 did. Where a stream turned back beside itself, each leg took the other leg's water for its bank, so the cut shrank to 5 cm and the bed ended above the water. Now 52 of 53 lie below it, and `CaveTests.SeedsGrowEveryClassAndPass` checks both seeds of both boxes.
- Carved mesh: in the hot dry mounds, seed 9 fails `WorldChecks.CheckTileBorders`: 77 of 43720 faces along tile borders are folded.
- Camera boom: nothing in `CameraBoom.Clear` limits the height reads of one boom. `CameraBoom.EditedGroundReadsHeightOncePerSample` caps them at 96, twice its samples. On the generated world it used before, 8 of 18432 booms at waterfalls and slabs read more, up to 117; on the hot dry mounds 5 of 53024 do, up to 135. The few booms the test samples stay below the cap in both.
- Shrines: `Town.DistrictsFollowTheLand` asks that a shrine stands no lower than the middle house of its town. The generator does not promise that: it gives the shrine the highest free civic site. In 3 of 38 towns with a shrine, all nearly flat, the shrine stands 5 to 9 cm below the middle house. The test should ask for the highest free civic site.

## Open points

- `CLAUDE.md` rule 14 now says the same (Zach approved the wording 12-23): feature tests run on a small authored world (`Sandbox` or `Mini`) unless the fact is about what generation makes by itself, and say why.
- `Features.LatticeStepM` follows the game cell now. When the game moves to 4096 cells it becomes 5.6 m at every world size, and generated caves change with it.
- No test uses the seed search of `TestSeeds` any more; `pins.sh` only renews the output pin.
- `Cliffs.Place` has no caller.

## The river delta trial

One coast, two valleys, a shallow shelf; four seeds for each row. "Delta" is how many of the four grew a delta that splits.

| Ground km | Cell m | Delta | Build s | Peak memory |
|---|---|---|---|---|
| 8.64 | 90 | 4 | 0.8 | 84 MB |
| 8.64 | 45 | 4 | 2.3 | 128 MB |
| 8.64 | 11.25 | 4 | 4.3 | 650 MB |
| 8.64 | 5.625 | 3 | 11.7 | 2.5 GB |
| 5.76 | 90 | 0 | | |
| 5.76 | 45 | 1 | | |
| 5.76 | 11.25 | 2 | 2.6 | 369 MB |
| 5.76 | 5.625 | 1 | 6.4 | 1.2 GB |
| 2.88 | any | 0 | | |

8.64 km is the smallest ground of the three that grows a delta on every seed, and at 5.6 m cells it lost one of four. About ten layouts of rise, shelf and rain were tried before this one.

## At 5.6 m cells

- Sandboxes read their cell size from `WorldConfig.GameCellMeters` and state their sizes in metres, so they follow the switch without an edit.
- The 100 test cases on boxes ran on a copy with 5.6 m cells: 93 pass and 7 fail. Before main fixed the feature tile at 360 m on every grid it was far worse: the tile counted cells, so a cave tile shrank to 180 m and the boxes held no hall, labyrinth or branching cave.
- The seven have to be settled before the switch. One was a fault in generation and six are test layout. The fault and the stair box are fixed:
  - `SeedsGrowEveryClassAndPass`, generation, fixed in generator 488: a cave brook whose spring lay lower than the pool it ended in stepped up behind its first row. `CaveBrooks` held the level at the end pool but gave the head the spring's own level. Now a spring or pool feeds a brook only if it stands no lower than the pool the brook ends in. It counted no cells: 1 of the 27 brooks that end in a pool at 11 m cells had a low spring too.
  - `CaveFallsDropIntoTheirShaftPools`, layout: falls are rare. Sixteen seeds of the hall box hold 5 in 92 brooks at 11 m cells and 2 in 92 at 5.6 m, and those two are not in the two seeds the test asks.
  - `CaveObjectsMatchAcrossRuns`, `LowStalactiteFails` and `FloatingStalactiteFails`, layout: dripstone grows only in soluble rock, and the seed and the height of the cave pick the rock. The box starts its cave at the foot of a hillside, which the finer grid draws about 3 m lower. 3 of 12 seeds hold no stalactite at 11 m and 4 of 12 at 5.6 m, among them seed 1, which the tests use. Seeds 3, 5 and 8 to 12 hold 60 or more at both.
  - `TerrainStageSkipsClimateAndBiomes`, layout: 100,000 mm of rain cut a bed one cell wide and up to 4.6 m deep into ground that skips erosion, and the limit is 0.7 of a cell. A baked 4096 world has rivers and no such bed.
  - `StairWallsRunUnbrokenAlongDeepSidesAndNeverFloat`, layout, fixed: the ridged town box left deep sides to chance. Ten of its seeds held 227 treads at 11 m cells and 105 at 5.6 m, and the two seeds the test asks lost theirs. The box is now one slope that falls 0.30 along the lane and 0.12 across it. It is stated in metres and its edges lie on grid points of both cell sizes, so both grids draw the same planes and the cell size does not enter:
    - A tread is as high as the highest ground within 1.95 m of the lane's middle, and its bank is read at 2.25 m. On a lane straight down the slope the low side is 4.2 m x 0.12 = 0.50 m deep, plus 0.08 m of fall along the tread. A lane that winds down has more. The test counts a side from 0.45 m. The high side stays shallow.
    - Seeds 1 and 2 hold 16 and 22 deep treads at 11 m cells, against 8 and 5 before.
    - A model of the lane, the treads and the ground's roughness, without a world, gives at least 14 deep treads in each of 200 layouts at 11 m cells and at least 12 at 5.6 m. The test itself has not run at 5.6 m yet.
    - The box brings its own hamlet: the one of the content with a straight lane of 40 m. With the content's bent lane of 24 m, six trial slopes left 0 to 10 deep treads a seed.
- A box over the same ground has four times the cells. The delta trial took 2.5 to 2.7 times as long and 3.2 to 3.8 times the memory.
- The minis at 90 m and 45 m cells keep their cost: they stand for the 256 and 512 worlds that the seeds used.
