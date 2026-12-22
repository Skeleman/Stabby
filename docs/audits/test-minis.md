# Which tests need a generated world

Every test or merged step that reads `TestSeeds` or a whole generated world,
at generator 482: 160 of them. "Goes to" says where the fact belongs.

- **sandbox**: a `Sandbox` preset, or one more preset of the same kind, shows
  the same fact without erosion.
- **mini**: a small world from an authored sketch, run through every real
  stage at a real cell size, shows it.
- **seed**: the fact is about what generation makes by itself, or the test is
  about generated worlds as such (round trips, pins, the cache). It stays.
- **sweep**: the fact is a rate over seeds.

Counts: 54 sandbox (11 of them already), 17 mini, 86 seed, 3 sweep. A row with
two places counts under the first.

"Already" marks a test that reads a box today and only shares a helper with
tests that read a seed.

| Test | Fact | Goes to |
|---|---|---|
| AreaGrid.StaticLayerFilesEveryTownAnchorUnderItsCell | town anchors sit in the shared index | sandbox (Town) |
| AreaGrid.StaticLayerFaultCatchesAMisfiledAnchor | the check sees a misfiled anchor | sandbox (Town) |
| BiomeBorder.ColourAndPlacementAgree | border wobble moves colour and scatter alike | seed |
| BiomeBorder.VariantsVaryAndSurviveTheWorldFile | generated variants vary and load back | seed |
| BuildMemory.FragilePinsAreTheLateOrOnlyHits | how fragile pins are named | seed |
| BuildMemory.OutOfMemoryInALoadFailsInsteadOfRebuilding | the cache never rebuilds on low memory | seed |
| BuildMemory.Probe | build memory of a real world | seed |
| CameraBoom.EditedGroundReadsHeightOncePerSample | height reads per boom sample near edits | seed |
| CarvedMesh.SkipPathMatchesFullPathInLabyrinthChunks | fast cave mesh equals the full mesh | sandbox (labyrinth) |
| CarvedMesh.RowSlabsMatchOneSequentialPassInLabyrinthChunks | parallel rows equal one pass | sandbox (labyrinth) |
| CarvedMesh.FaceSimplifyKeepsOutlineAndClosure | simplified cave mesh stays closed | sandbox (labyrinth) |
| CarvedMesh.FaceSimplifyLeavesNoBladesOnOverhangs | no slivers on overhangs | mini (cliff) |
| CarvedMesh.TileBordersMeetOnTheSurfaceWhereAFaceMissesTheBorderPlane | tile seams meet in caves | sandbox (labyrinth) |
| CarvedMesh.SteepTileBordersStaySmoothWhateverTheEditCount | steep seams stay smooth | sandbox (labyrinth) |
| CarvedMesh.EditsPickedPerCellMatchTheWholeList | per-cell edit pick equals the whole list | sandbox (labyrinth) |
| CarvedMesh.CaveRockHasNoJumpBetweenItsBeds | cave rock has no jump between beds | sandbox (labyrinth) |
| CaveFabric.PlacedCavesTakeTheirRock | caves through several rocks take each one's look | seed |
| Cave.SeedsGrowEveryClassAndPass | generation makes every cave class | seed |
| Cave.LabyrinthDarkensAwayFromMouths | light falls off from the mouths | sandbox (labyrinth) |
| Cave.HallsBuildAtFullSize | halls fit a full-size world | seed |
| Cave.HallWallNormalsFollowTheField | hall normals follow the field | sandbox, already |
| Cave.TunnelsAreNarrowFineAndVaried | generated tunnels vary in width | seed |
| Cave.PinchedTunnelIsTooNarrow | the check sees a pinched tunnel | sandbox, already |
| Cave.FilledTunnelLeavesChambersUnreachable | the check sees a blocked tunnel | sandbox, already |
| Cave.BridgeSunkInRockFails | the check sees a sunken bridge | sandbox, already |
| Cave.CaveFallsDropIntoTheirShaftPools | falls end in a pool; at most a third of brooks fall | seed |
| Cave.ChamberPoolsSitInTheirCarveAndHallsHoldTheLargest | pools stay in their carve, halls hold the largest | seed |
| Cave.CavePoolKeepsItsWaterAroundAColumnAtItsCentre | a centre column leaves the pool wet | sandbox (wide pool) |
| Cave.LargeDripstoneIsCaveRockOnlyWhereRockDissolves | large dripstone only in soluble rock | seed |
| Cave.CaveObjectsAreCommonAndPass | how common cave objects are | sweep |
| Cave.CaveLightsAreSporadicAndPass | how common cave lights are | sweep |
| Cave.CaveObjectsMatchAcrossRuns | cave objects are deterministic | sandbox, already |
| Cave.StalagmiteInAPassageFails | the check sees a blocked passage | sandbox (Tunnels) |
| Cave.LowStalactiteFails | the check sees a low stalactite | sandbox, already |
| Cave.CaveObjectsOffTheirRockLeaveNoStamp | an object off its rock is caught | sandbox (Tunnels) |
| Cave.FloatingStalactiteFails | the check sees a floating stalactite | sandbox, already |
| Cave.IceCavesFormOnlyInColdGroundWithIcicles | ice caves are cold and hold icicles | sandbox (Tunnels, cold) |
| Cave.ObsidianCavesFormInHotDryGroundWithLavaPools | obsidian caves are hot, dry, lit by lava | sandbox (Tunnels, hot) |
| Cave.CrystalCavesCarveFacetedCellsLinedWithCrystals | crystal cells are faceted and lined | sandbox, already |
| Cave.CrystalOffItsRockOrOutsideItsCellFails | the check sees a stray crystal | sandbox, already |
| CoatContrast.NeighbouringFamiliesContrast | neighbouring coats differ in generated worlds | seed |
| CoatContrast.FlagsLookalikeNeighbours | the check sees lookalike coats | seed |
| Creature.SharedPartSpeciesSpawnInTheirBiomesOnSomeSeed | ten species spawn in their biomes | seed, split per species |
| DensityBudget.DoubleDensityDoublesScatterAndBarelyMovesStructures | density scales scatter, not structures | seed |
| Discovery.EveryLandmarkMeetsTheSharedBoundaryRules | sites keep the shared rules on real ground | seed |
| Discovery.FeaturePassSitesStayValid | sites stay valid on final edits; every kind appears | seed, split per kind |
| Discovery.BuiltSitesMatchBetweenTheFeaturePassAndTheFinalField | built sites equal in both passes | seed |
| Discovery.StoneRingsAppearAndReachTheirChunks | rings seat level and reach their chunks | sandbox (Wood) + sweep |
| Discovery.CampsitesAppearByForestsAndRiversAwayFromRings | camps by woods and rivers | sandbox (Wood) + sweep |
| Discovery.ShrinesAppearBesideRoads | shrines stand beside roads | seed |
| Discovery.WolfDensLeanOnBoulders | dens lean on a boulder | seed |
| Discovery.OverlooksAppearOnOpenRims | overlooks sit on open rims | seed |
| Discovery.LoneInnsStandOnRoadShouldersFarFromTowns | inns sit on road shoulders far from towns | seed |
| Discovery.MonumentsStandLevelOnHighGround | monuments stand level on high ground | sandbox (Hills) |
| Discovery.GreatMushroomsCrownDampForestMounds | great mushrooms crown damp mounds | sandbox (Hills, damp) |
| Discovery.LodestonesCrownDryHighGround | lodestones crown dry high ground | sandbox (Hills, dry) |
| Discovery.BurntCampsSitDryOpenWoodsAwayFromRivers | burnt camps in dry open woods | sandbox (Wood) |
| Discovery.PetrifiedForestsLieOnDryOpenGround | petrified forests on dry open ground | sandbox (Flat, dry) |
| Discovery.EruptedRockAtTheSurfaceWearsItsOwnGround | fresh lava and ash wear their own ground | mini (volcano) |
| Discovery.PlantsWaitForEruptedGroundToSettle | plants wait on young lava | mini (volcano) |
| Discovery.VolcanoHoldsACraterPoolBelowItsRim | a crater pool sits below its rim | mini (volcano) |
| Discovery.ShipwrecksLieOnSeaShores | wrecks lie on sea shores | sandbox (Island) |
| Discovery.WatchtowersStandOnHighGround | watchtowers stand on high ground | sandbox (Hills) |
| Discovery.SunkenTemplesStepDownIntoLakes | temples step into a lake | sandbox (Pond) |
| Discovery.FumaroleFieldsSitOnHotspotGround | fumaroles sit on hot ground | mini (volcano) |
| Discovery.SaltTowersStandOnDryBasinFloors | salt towers on dry basin floors | sandbox (Flat, salt) |
| Discovery.BonesLieOnSteadyDryGround | bones lie on steady dry ground | sandbox (Flat, dry) |
| Discovery.HotSpringsSitInHotspots | springs sit on hot ground, in 2 of 4 worlds | mini (volcano) + sweep |
| Discovery.GeysersAndMudPotsSitOnSteadyGround | vents sit on steady hot ground | mini (volcano) |
| Discovery.BogPoolsSitShallowInWetland | bog pools are shallow, in wetland | sandbox (Flat, wetland) |
| Discovery.OasesHoldWaterAmongPalms | an oasis holds water among palms | sandbox (desert dunes) |
| Discovery.PoolShoresWanderAndHoldTheirWater | pool shores wander and hold | seed |
| Discovery.VentPoolsHoldWaterOnSeed2At2048 | a full-size regression | seed |
| Discovery.QuicksandPatchesSitOnWetSand | quicksand on wet sand | sandbox (Island, desert) |
| Discovery.LoadedWorldPlacesTheSameDiscoveries | a loaded world places the same sites | seed |
| DungeonLink.RebuiltFieldKeepsLinkEdits | dungeon to cave links survive a rebuild | seed |
| DungeonLink.LinksJoinDungeonsToWalkableDarkCaves | links join dungeons to dark caves | seed |
| DungeonLink.SurfacedOrStrayLinksAreCaught | the check sees a bad link | seed |
| FineGrid.FourKCellsPlaceFeaturesOnTheGrid | features sit on the grid at 4096 cells | seed |
| Foliage.UndergrowthPlacesInDefaultWorld | undergrowth places in its biomes | seed |
| GeoFields.GeoFieldsAreDeterministicAndHoldEveryRockKind | a world holds every rock kind | seed |
| GeoFields.WallDetailFollowsRockAndWater | wall detail follows rock and water | seed |
| GeoFields.CavesFavourLimestoneAndBasaltAndAvoidShale | cave rate per rock over 24 seeds | sweep |
| GeoFields.ForestZonesFollowRockAndFloodplains | forest zones follow rock and floodplain | seed |
| GroundBake.PlayLoadRunsNoGenerationStage | loading runs no generation | seed |
| GroundBake.StoredGroundMatchesTheLiveStage | baked ground equals live ground | seed |
| GroundBake.AdoptedCachesPlaceTheSameObjects | baked caches place the same objects | seed |
| GroundBake.CorruptPackedChunkFallsBackToLivePlacement | a corrupt chunk falls back | seed |
| GroundBake.CorruptChunksOrGroundAreRejected | corrupt bakes are refused | seed |
| GroundBake.LoadedWorldReadyToPlaceMatchesTheHost | a loaded world matches the host | seed |
| Household.EveryTownHomeHoldsOneConsistentHousehold | households are consistent | sandbox (Town) |
| Household.HouseholdsCarryCultureNamesAndOwnedJobs | households have names and jobs | sandbox (Town) |
| Inn.InnsPlaceLevelInTheTestWorld | town inns stand level | seed |
| LoneAnchor.LoneKindsHoldUniqueAnchorsThatDecodeToTheirDefinition | lone anchors are unique | seed |
| Mine.MinesAreWalkableGridAlignedAndTimbered | mines are walkable | seed |
| Mine.NpcSitesStandClearInMines | mine work sites stand clear | seed |
| NaturalObject.LargeBouldersBecomeSolidEditsAndSmallOnesStayObjects | large boulders are edits | seed |
| NaturalObject.FallBouldersLieBelowTheirFallsAndThinTheScatter | boulders lie below falls | seed |
| ObjectRegion.RegionsHoldTheirChunkColumnsAndCollideOnlyWhileResident | regions collide only while resident | seed |
| Object.ObjectPlacementIsDeterministicAndVaried | one world places every scatter kind | seed |
| Object.TorsAndHoodoosStandAsSolidAdds | tors and hoodoos are solid adds | seed |
| Object.TorBasesSitWholeOnGroundAndAPieceOverASlopeFails | tor bases sit whole | seed |
| Object.ButtesStandAsFlatToppedSolidOnDryAridGround | buttes are flat-topped, on dry ground | sandbox (Flat, dry) |
| Object.SeaStacksStandInSeaAcrossSeaLevelWithAnOpenArch | stacks cross sea level; an arch is open | mini (sea cliff) |
| Object.CenotesDropToWalkablePools | cenotes drop to walkable pools | seed |
| Object.SlotCanyonsWalkFromMouthToHead | slot canyons are walkable | seed |
| Object.TalusGathersAtCliffFeetAndDryOrWetLandStaysSparse | talus rate at cliff feet | seed |
| Object.RiverBanksGrowReedsBarsDriftAndWetStones | banks grow each bank kind | sandbox (River) |
| OutputPin.DefaultWorldMatchesPinnedFingerprint | generated output is unchanged | seed |
| PadWork.FillEdgesAreWalledAndTheCheckFailsWithoutWalls | filled pads are walled | sandbox (Town, slope) |
| PadWork.PlotWithoutABuildingGetsTheSameEdges | empty plots get the same edges | sandbox (Town, slope) |
| People.TownsGetOneCapitalOnePrimaryPerPeopleAndMixes | peoples spread over a world's towns | seed |
| Road.RoadsLinkTownsAndPassTheCheck | roads link a world's towns | seed |
| Road.RoadsAreDeterministicAndMatchThePlacedWorld | roads are deterministic | seed |
| Road.RoadChunkFilterKeepsEveryObjectOnARoadAndOnlyRealObjects | the road filter drops no object | seed |
| Road.BridgesRefuseDryAndOverlongSpans | dry and long spans are refused | seed |
| Road.BridgesStandAtLeastTheSpacingApartUnlessTheyShareACrossing | bridges keep their spacing | seed |
| Road.SteepPathsGetGradeStepsWithinRiseAndSpacingLimits | steep paths get steps | sandbox (Town, slope) |
| Road.RoadTunnelsAreWalkableAndMeetTheirRoads | road tunnels are walkable | seed |
| Scenario.ScenarioHolds | authored scenarios hold | seed, authored already |
| Slab.PlacedSlabsPassTheirCheck | placed slabs pass the check | mini (cliff) |
| Slab.PlacedSlabsMeshTheSameOnEveryPath | slab mesh is equal on both paths | mini (cliff) |
| Slab.FallenBlocksRestAtTheFoot | fallen blocks lie at the foot | mini (cliff) |
| Slab.NoRockHangsLooseBetweenTheCuts | no loose rock between cuts | mini (cliff) |
| Slab.SlabsKeepTheOverhangsACaveWasCheckedWith | slabs keep a cave's overhang | mini (cliff) |
| Stair.SteppedSegmentsGetTreadsThatSitOnTheGround | treads sit on the ground | sandbox, already |
| Stair.StairWallsRunUnbrokenAlongDeepSidesAndNeverFloat | stair walls run unbroken | sandbox (stepped town) |
| Structure.PlacedStructuresSitLevelOnTheirSeats | structures sit level | seed |
| TestWorlds.PinnedWorldHasCavesRiversTownInnDungeonAndMine | one world holds every stage's output | seed |
| TestWorlds.CachedWorldsMatchFresh | the cache equals a fresh build | seed |
| TestWorlds.RockStageOnFreshWorldMatchesGroundCacheLoad | the rock cache equals a fresh build | seed |
| TestWorlds.PlacedWorldsMatchFresh | the placed cache equals a fresh build | seed |
| TollHouse.RiverTownBridgesGetATollHouseBesideTheRoad | a town bridge gets a toll house | seed |
| Town.TownsPlaceTheirSitesAndPassTheCheck | a world raises its towns | seed |
| Town.EachTownRaisesOneLandmarkOnHighCentralCivicGround | one landmark per town, high and central | seed |
| Town.MinesRaiseSiteQualityAndTownsRecordTheirResource | a mine raises a poor site | seed |
| Town.HighGroundAndFertileSoilBecomeTownReasons | sites are chosen for height and soil | seed |
| Town.DistrictsFollowTheLand | civic buildings follow the land | seed |
| Town.CraftQuarterTakesTheSmithyAndAWedgeOfPlots | the craft quarter takes a wedge | sandbox (Town) |
| Town.HarbourQuarterTakesTheWaterSide | a harbour takes the water side | sandbox (Town, coast) |
| Town.HillsideHousesStandInRows | hillside houses stand in rows | sandbox (Town, slope) |
| Town.RoadStepsAreNotLevelPlots | road steps are no plots | sandbox, already |
| Town.TownObjectsHoldAnchorsThatResolveToTheirChunk | town anchors resolve to their chunk | sandbox (Town) |
| TownWorks.RiverTownsGetAMillAndCoastTownsAQuay | river towns get a mill, coast towns a quay | seed |
| TownWorks.DryFarmTownsGetAWindmillAndAdobeTownsAGin | farm towns get a windmill, dry ones a gin | sandbox (Town, farm and dry) |
| WaterBlock.FeatureIndexAnswersEveryCellLikeTheGrids | the water index equals the grids | seed |
| WaterQuery.SamplesEachLiquidKind | each liquid answers as itself | seed |
| WaterQuery.SeaMouthsMarkThePlumeAndHideTheSeaUnderTheRibbon | river mouths mark a plume | mini (delta) |
| Weathering.WeatherCodesDecodeAndSeaIsSalt | weather codes decode, shores are salt | seed |
| WorldFile.BakedWorldLoadsBackStable | a world loads back unchanged | seed |
| WorldFile.OverhangsSurviveTheFile | overhangs load back | mini (cliff) |
| WorldGuard.SharedWorldsAreUnchanged | no test writes to a shared world | seed |
| WorldGuard.PlantedWriteIsCaught | the guard sees a write | seed |
| World.GameScaleWorldPlacesFeaturesAndPassesChecks | a 512 world passes every check | seed |
| World.PinnedTerrainRaisesMorainesDeltasAndRainShadows | deltas, rain shadows, moraines | mini (delta, peaks) + seed |
| World.SplitFallsKeepOrderedLipRunsInsideTheirSheet | split falls keep lip order | seed |
| World.DrySeedsGrowRimLips | dry rims grow lips | mini (cliff) |
| World.WorldsHaveRiversLakesAndMountains | a world has rivers, lakes, mountains | seed |
| World.GeologyContentMatchesSchema | geology content is used as authored | seed |
| World.StrataBandsFollowThickness | strata follow thickness | seed |
