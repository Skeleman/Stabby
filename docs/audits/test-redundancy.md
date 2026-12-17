# Test redundancy audit (2026-12-17, main e3a54619)

Merge checks run 12-38 min against a 10 min target. Most of that is tests waiting on whole-world builds: in the last check, 71 tests waited 3477 s in total at the world gate. This audit sorts every test in tests/Stabby.World.Tests by Area (the first `Trait Area` of its class) into five groups:

- **Redundant**: asserts what another test or a sweep group already asserts.
- **Mergeable**: builds or places the same world as other tests for small separate asserts.
- **Sandbox**: checks a rule that a hand-built world of about 50 m could show.
- **Keep**: checks what generation produces.
- **Moved**: tests that b/test-sandbox already moves. They are listed once per Area and not classified.

## How costs were read

- **Time** is the first-run time in out/check/test-first.log. It includes waiting on shared builds and the gate. "alone" is the solo re-run in out/check/test.log.
- **Est. save** is the build CPU a change removes when the world cache is cold. A merge that touches src/ always starts cold, because the cache key hashes src and content.
- **Unit build costs** come from the sweep logs and the solo re-runs:

  | World | Approx. cost |
  |---|---|
  | generated 256 | 4-10 s |
  | placed 256 | 15-25 s |
  | placed 512 | 100-130 s |
  | placed 1024 | 2-6 min |
  | placed 2048 | 3-4 min and about 585 MB of cache |

- **Wall time saved** is roughly a third of the CPU figure. Builds run in parallel, but the memory gate serialises the 512 and 2048 builds.
- **The sweep.** check.sh sweeps every WorldChecks group on seeds 8-13 at 256 and seeds 12-13 at 512. Its "sites" group runs every discovery fault on every discovery. A test whose only extra assert is `XFault == null` on one of those worlds repeats the sweep. The sweep runs in its own process, so tests cannot reuse its worlds.

## Summary

| Area | Redundant | Mergeable | Sandbox | Keep | Moved by sandbox branch | Est. build CPU saved (cold cache) |
|---|---|---|---|---|---|---|
| Caves | 1 | 1 | 20 | 41 | 0 | 2190 s |
| Content | 0 | 0 | 1 | 6 | 0 | 20 s |
| Creatures | 0 | 0 | 0 | 17 | 10 | 0 s |
| Discoveries | 1 | 19 | 2 | 9 | 9 | 275 s |
| Materials | 0 | 0 | 0 | 2 | 0 | 0 s |
| Mesh | 1 | 8 | 2 | 22 | 0 | 346 s |
| Objects | 1 | 2 | 0 | 63 | 5 | 30 s |
| Roads | 0 | 2 | 0 | 6 | 0 | 0 s |
| Rock | 0 | 4 | 0 | 12 | 0 | 20 s |
| Sky | 0 | 0 | 0 | 17 | 0 | 0 s |
| Terrain | 2 | 5 | 5 | 22 | 0 | 890 s |
| Tools | 0 | 0 | 0 | 64 | 0 | 0 s |
| Towns | 0 | 7 | 2 | 45 | 5 | 80 s |
| Water | 0 | 1 | 0 | 18 | 0 | 15 s |
| **Total** | 6 | 49 | 32 | 344 | 29 | 3866 s |
The table covers 460 of the 472 methods. The other 12 are LintTests methods whose bodies are embedded code strings, so the inventory script could not parse them. All 12 are unit tests and Keep.

Estimated wall time saved: about 20-25 min of build CPU, which is roughly 6-9 min of check wall time on a cold cache.

### Top savings

1. **Caves 512 seed loops (about 1700 s).**
   - CaveTests' Samples fixture places seeds 1-16 at 512. CaveFallsDropIntoTheirShaftPools adds seeds 17-19 and ChamberPools adds seed 49.
   - Loop over the class pins instead (1, 2, 27, 30, 32 and the crystal world). The CheckCaves and CheckCaveBrooks parts already run in the sweep caves group.
2. **2048 worlds from four to one (about 600 s CPU and 1.7 GB of cache).**
   - Keep 2@2048 for VentPools.
   - Move BouldersLeaveNoFootGapAt2048 and SunkenTemples (now 3@2048) and HallsBuildAtFullSize (now 5@2048) onto it with pins.
   - SpringsWalledInOutsideTheirMouthAreDropped (7@2048) becomes a sandbox test.
3. **DrySeedsGrowRimLips (about 500 s).** It places seeds 16-45 at 256 just to count lips, and most of those seeds exist only for this test. Two pinned seeds are enough.
4. **Uncached rebuilds of the same worlds (about 310 s CPU, plus gate slots).** The rebuilds come from these tests:
   - SameSeedSameWorld and FingerprintCovers
   - ChunkTests: 7 Gen(42) builds
   - WaterBlock: Fresh(13)
   - WorldFile: 8 fresh builds of 3@128 and 2 at 256
   - ChunkZip: 2 builds of 7@128
   - The six World Cfg builds
   - ContentParity: full generation just to read a sketch

   CachedWorldsMatchFreshGenerationBitForBit is the one determinism test; the others should reuse its fresh world or a sandbox.
5. **Seed loops on generated terrain (about 420 s).**
   - RainShadows, Moraines and Deltas each loop over World 1-20. Merge them into one loop over 3 pinned seeds.
   - FineGrid builds 12 fine4k worlds; 2 are enough.
   - Dune builds a custom world; a flat desert sandbox does instead.

### Cross-cutting notes

- **Drop sweep lines from Keep tests.** Several Keep tests also call a sweep group:
  - GameScale: WorldChecks.Run
  - Roads: the roads check
  - Towns: the sites/work check
  - CaveObjects/CaveLights: Pass

  Drop those lines and keep the presence asserts.
- **Merging on cached worlds saves little.** Merges between tests that share an already-cached world (Discoveries presence, Slab, Bridges, Shed) save under 20 s each. Their main value is fewer test methods to maintain.
- **Cheap sandbox candidates.** The cave mutation tests ("...Fails") are sandbox candidates, but they reuse pinned worlds that Keep tests build anyway. Moving them saves time only once the pins themselves go.

# Tests by Area

## Caves


### Redundant

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Cave.StreamsRunDownhillToSpringsPoolsOrSinks | placed 1-10 @512 | 3s | - | CheckCaveBrooks runs in the sweep caves group on 8 seeds |

### Mergeable

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Cave.HallsBuildAtFullSize | FullSizeHall pin 5 @2048 | 26s | 200 s | share one 2048 world with the other 2048 tests |

### Sandbox candidates

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Cave.SpringsWalledInOutsideTheirMouthAreDropped | placed 7 @2048 | 1s | 200 s | drop rule; a hand-built spring and mouth does; the 2048 world exists only for it |
| Cave.WarmWorldsGrowNoIceCaves | Make 1 @512 uncached | 54s | 50 s | climate gate on cave class; a warm sandbox cave |
| Cave.WetWorldsGrowNoObsidianCaves | Make 1 @512 uncached | 39s | 40 s | as above, wet |
| Cave.PinchedTunnelIsTooNarrow | pin @512 (reused) | 2s | - | mutation of a check; any hand-built tunnel |
| Cave.FilledTunnelLeavesChambersUnreachable | pin (reused) | 0.3s | - | mutation |
| Cave.BridgeSunkInRockFails | pin (reused) | 2s | - | mutation |
| Cave.UphillOrStrandedStreamFails | pin (reused) | 0.4s | - | mutation |
| Cave.SinkWithoutItsHoleFails | pin (reused) | 0.3s | - | mutation |
| Cave.LavaPoolOnAPassageFails | Lava pin (reused) | 0s | - | mutation |
| Cave.CaveLightOffTheFloorFails | pin (reused) | 0.4s | - | mutation |
| Cave.CaveObjectsOffTheirRockLeaveNoStamp | pin (reused) | 0.9s | - | mutation |
| Cave.CarveOverTheSeaFails | placed 1 @512 | 0.1s | - | mutation |
| Cave.SpringRunningBackIntoItsMouthFails | placed 2 @512 | 0.7s | - | mutation |
| Cave.CavePoolOutsideItsChamberOrLeakingFails | pin (reused) | 0.7s | - | mutation |
| Cave.StalagmiteInAPassageFails | pin (reused) | 0.8s | - | mutation |
| Cave.LowStalactiteFails | pin (reused) | 0.7s | - | mutation |
| Cave.FloatingStalactiteFails | pin (reused) | 0.7s | - | mutation |
| Cave.CrystalOffItsRockOrOutsideItsCellFails | Gem (reused) | 0.7s | - | mutation |
| Mine.FloatingTimberIsCaught | Default (mutation) | 0.4s | - | mutation; any hand-built shaft |
| DungeonLink.SurfacedOrStrayLinksAreCaught | Default (mutation) | 0s | - | mutation |

### Keep

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Cave.SeedsGrowEveryClassAndPass | placed 1-8 + 30 @512 (Warm 1-16) | 64s | 1300 s | class coverage is output; its CheckCaves part repeats the sweep caves group. Drop the Warm 1-16 fixture and loop over the class pins only |
| Cave.TunnelsAreNarrowFineAndVaried | placed 1-8 @512 | 1s | - | cut to pins (counted above) |
| Cave.CaveFallsDropIntoTheirShaftPools | placed 4-19 + pin @512 | 97s | 300 s | forces 512 seeds 17-19; pin one fall seed |
| Cave.ChamberPoolsSitInTheirCarveAndHallsHoldTheLargest | placed 1-8, 49 @512 | 74s | 100 s | seed 49 exists only for this; pin |
| Cave.LargeDripstoneIsCaveRockOnlyWhereRockDissolves | placed 1-5 @512 | 1s | - | cut to pins |
| Cave.CaveObjectsAreCommonAndPass | placed 1-5 @512 | 15s | - | cut to pins; the Pass part is the sweep |
| Cave.CaveLightsAreSporadicAndPass | placed 1-4 @512 | 12s | - | cut to pins |
| Cave.CaveObjectsMatchAcrossRuns | pin @512 | 1s | - | determinism of cave objects |
| Cave.CavePoolKeepsItsWaterAroundAColumnAtItsCentre | pin @512 | 0.9s | - | output |
| Cave.LabyrinthDarkensAwayFromMouths | Labyrinth pin | 0.4s | - | output |
| Cave.IceCavesFormOnlyInColdGroundWithIcicles | IceCave pin 27 @512 | 0.4s | - | output |
| Cave.ObsidianCavesFormInHotDryGroundWithLavaPools | LavaCave pin 32 @512 | 0.8s | - | output |
| Cave.CrystalCavesCarveFacetedCellsLinedWithCrystals | custom 1 @512 | 4s | - | output |
| Cave.HallWallNormalsFollowTheField | CaveHall pin 30 @512 | 51s | - | output |
| Cave.CrystalCellWallsAreFaceted | unit | 0s | - | unit |
| Cave.SchemaMatchesContent | unit | 0s | - | unit |
| Cave.FallbackMustNameAPlainClass | unit | 0s | - | unit |
| CaveFabric.PlacedCavesTakeTheirRock | Labyrinth pin | 0.9s | - | output |
| CaveFabric.EveryRockDrawsWithoutFoldedFaces | unit | 5s | - | mesh rule, no world |
| CaveRock.CavesFavourLimestoneAndBasaltAndAvoidShale | placed 1-24 @512 | - | - | Sweep category, skipped in merge checks; would cost 24 worlds if run |
| GeoFields.GeoFieldsAreDeterministicAndHoldEveryRockKind | World 13 | 0.4s | - | cheap |
| WallDetail.WallDetailFollowsRockAndWater | World 13 | 1s | - | cheap |
| Mine.MinesAreWalkableGridAlignedAndTimbered | Default | 54s | - | output on Default |
| Mine.NpcSitesStandClearInMines | Default | 50s | - | output on Default |
| DungeonLink.RebuiltFieldKeepsLinkEdits | Default | 34s | - | rebuild path |
| DungeonLink.LinksJoinDungeonsToWalkableDarkCaves | Default | 14s | - | output |

### Keep: unit tests, no world

- CaveFabric: PackedFabricAndDipKeepTheirValues, WallsDifferByRockAndDip
- Dungeon: CryptDungeonVariantsHaveSoundLayouts, CryptStyleResolvesStoneAndTrimFromTheLibrary, DungeonLayoutsAreConnectedOverlapFreeAndDeterministic, EveryPortalHasTheSameProfileSoModulesJoinSeamlessly, ModulesAreDeterministicFallPerTierAndStayInTheirCell, StairsClimbOneStoreyBetweenPortals, WallsBlockWalkersAndPortalsLetThemThrough
- DungeonLink: BreachesPickAStubAndPointOutOfIt
- Shelter: FloorIsTheTopmostSolidUnderTheReach, HouseRoofFollowsYawAndOpenGroundStaysOpen, OverhangAndCaveAreShelteredOpenGroundIsNot, ShelterVolumeLiesUnderRoofPiecesForEveryVariant, TreeCrownShelters

## Content


### Sandbox candidates

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| ContentParity.GeneratedSketchesMatchLegacyWriterAndReader | full gen 3, 9, max @64 | 112s | 20 s | uses only the sketch; build the sketch alone |

### Keep

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Scenario.ScenarioHolds | 6 authored scenario worlds | 709s | - | authored cases the seed sweep never builds; groups and Find both needed |
| Scenario.ScenarioNamesAreUnique | unit | 0s | - | unit |

### Keep: unit tests, no world

- ContentParity: BiomesMatchLegacyReader, MalformedBiomesFailInBothReaders, MalformedSketchFailsInBothReaders, SketchFilesMatchLegacyReader

## Creatures


### Keep

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Creature.SharedPartSpeciesSpawnInTheirBiomesOnSomeSeed | World 1, 2, 3, 13 | 2s | - | output; cached worlds |

### Keep: unit tests, no world

- Creature: AssemblyIsDeterministicAndVariesBySeed, ClearHeadingsNeverCutAWetCorner, CreatureContentMatchesSchema, DeerLoadsFromSharedParts, DrivesRiseSateAndChooseByPriority, FenWaderIsABipedWithTaperedCurlingTentacles, FleeingHerdTurnsAlongTheShore, HareDartsAndFleesEarlyBoarStandsLonger, HerdNoticesFreezesBoltsAndSettles, MirroredPartsFlipAndChildrenFollowTheirParent, RigsFitAnimationScratchCaps, SharedPartSpeciesBuildAndVaryInsideTheirRanges, SlotBodiesBuildFromDataAndNeverSpawn, ValidateRejectsBrokenDefinitions, WaryRadiiComeFromReachPixels, WingPartFoldsAtRestSpreadsWhenAlertAndFlapsOnTheRun

### Already moved by b/test-sandbox (not listed above)

YoungShareTheBodyWithAgeProportions, HerdsCarryYoungLedByAnAdult, SpringAndMudPoolsGetSparseDrinkSpots, SpawnPlanPassesWorldChecks, HerdsFindWaterGrassAndBeds, EachSpeciesLivesInItsBiomesBelowItsMaxSlope, HerdsWakeAndGrazeBelowTheirMaxSlope, SpawnPlanVariesBySeed, HerdsShareOneSeedFromTheirOwnStream, DeerFleesAStalkingWolfOnFlatGround

## Discoveries


### Redundant

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Discovery.RemoteSitesBuildAndKeepTheirFaultsClear | Default 13 | 11s | 5 s | LostCamp and Ranger faults run in the sweep sites group on seed 13 |

### Mergeable

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Discovery.BuiltSitesMatchBetweenTheFeaturePassAndTheFinalField | placed 1 @256 | 113s (26s alone) | 20 s | same comparison as FeaturePassDiscoveriesStayValid; one test, one field rebuild |
| Discovery.StoneRingsAppearAndReachTheirChunks | placed 1-4 @256 | 69s | 5 s | fault asserts repeat the sweep sites group; keep presence in one loop over seeds 1-4 |
| Discovery.CampsitesAppearByForestsAndRiversAwayFromRings | placed 1-4 | 68s (12s alone) | 5 s | as above |
| Discovery.ShrinesAppearBesideRoads | placed 1-4 | 68s (12s alone) | 5 s | as above |
| Discovery.HotSpringsSitInHotspots | placed 1-4 | 40s | 5 s | as above |
| Discovery.GeysersAndMudPotsSitOnSteadyGround | placed 1-4 | 28s | 5 s | as above |
| Discovery.WolfDensAppearWithTheirRocks | placed 1-4 | 3s | - | as above |
| Discovery.MonumentsStandLevelOnHighGround | Default 13 | 11s | - | faults are the sweep (13 is swept); merge presence into one seed-13 test |
| Discovery.WatchtowersStandOnHighGround | Default 13 | 11s | - | as above |
| Discovery.SaltTowersStandOnDryBasinFloors | Default 13 | 11s | - | as above |
| Discovery.LoneInnsStandOnRoadShouldersFarFromTowns | placed 6 | 16s | - | faults are the sweep; presence into the per-world test |
| Discovery.BonesLieOnSteadyDryGround | placed 2 | 15s | - | as above |
| Discovery.FumaroleFieldsSitOnHotspotGround | placed 6 | 18s | - | as above |
| Discovery.OverlooksAppearOnOpenRims | Overlook pin 2 | 14s | - | as above |
| Discovery.ShipwrecksLieOnSeaShores | Shipwreck pin 1 | 10s | - | as above |
| Discovery.OasesHoldWaterAmongPalms | placed 6 | 35s | - | as above |
| Discovery.QuicksandPatchesSitOnWetSand | placed 7 | 32s | - | as above |
| Discovery.PoolShoresWanderAndHoldTheirWater | Default | 18s | - | as above |
| Discovery.SunkenTemplesStepDownIntoLakes | placed 3 @2048 | 146s | 200 s | shares 3@2048 with BouldersAt2048; fold into the single 2048 world |

### Sandbox candidates

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Discovery.WatchtowerDoorsFaceDownhill | Default 13 | 0.7s | - | orientation rule; tower on a sandbox slope |
| Discovery.ObjectsKeepOutOfBogMargins | Default | 56s (15s alone) | 15 s | exclusion rule; one hand-built bog with scatter |

### Keep

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Discovery.FeaturePassDiscoveriesStayValidOnTheFinalEdits | placed seeds | 41s | - | feature pass vs final edits, not in the sweep |
| Discovery.BogPoolsSitShallowInWetland | placed 1-6 | 76s (19s alone) | 10 s | output; seeds 1-6 to the 1-4 already built |
| Discovery.EruptedRockAtTheSurfaceWearsItsOwnGround | placed 16, 5 | 1s | - | output |
| Discovery.PlantsWaitForEruptedGroundToSettle | placed seed | 0.9s | - | output |
| Discovery.VolcanoHoldsACraterPoolBelowItsRim | placed 16 @256 | 109s (27s alone) | - | output; seed 16 is the volcano pin |
| Discovery.VentPoolsHoldWaterOnSeed2At2048 | placed 2 @2048 | 231s | - | 2048 regression; make 2@2048 the one 2048 world. Its WorldChecks.Sites part is the sweep group at a size the sweep skips |
| Discovery.LoadedWorldPlacesTheSameDiscoveries | Get 13 + re-place | 97s (24s alone) | - | load path |
| Discovery.EveryLandmarkMeetsTheSharedBoundaryRules | content | 12s | - | landmark table rule |
| Discovery.GeyserCyclesDifferPerSite | unit | 0s | - | unit |

### Already moved by b/test-sandbox (not listed above)

AncientTreesStandInOldWoods, BurntCampsSitDryOpenWoodsAwayFromRivers, FairyRingsAppearOnLevelGround, FallenTreesLieInTheWoods, GreatMushroomsCrownDampForestMounds, HermitagesAppearDeepInTheWoods, LodestonesCrownDryHighGround, PetrifiedForestsLieOnDryOpenGround, RuinsAppearOnSteadyGround

## Materials


### Keep

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| CoatContrast.NeighbouringFamiliesContrast | Default | 0.8s | - | cheap |
| CoatContrast.FlagsLookalikeNeighbours | Default | 0.8s | - | cheap |

## Mesh


### Redundant

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Chunk.SameSeedSameChecksums | Gen 42 x2 @256 fresh | 161s | 20 s | generation determinism is CachedWorldsMatchFresh; chunk checksums need any world |

### Mergeable

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Chunk.GeneratedWorldEqualsItsRoundTrip | Gen 42 @256 fresh | 125s | 10 s | same round trip as WorldFile.BakedWorldLoadsBackStable |
| ChunkZip.DeflatedChunksRoundTrip | Gen 7 @128 fresh | 17s | 8 s | two fresh builds of one world; share one |
| ChunkZip.MalformedPayloadsAreRejected | Gen 7 @128 fresh | 17s | 8 s | as above |
| WorldFile.OverhangsSurviveTheFile | placed 5 @512 + Features.Place x2 | 83s | 40 s | reuse the placed edits of 5@512 instead of re-placing twice |
| WorldFile.OldFormatNamesTheBakeCommand | fresh 3 @128 | 17s | 10 s | 8 fresh builds of 3@128 across these three; build the bytes once |
| WorldFile.StaleOrTruncatedFilesAreRejected | fresh 3 @128 | 8s | 5 s | as above |
| WorldFile.MalformedHeadersAreRejectedBeforeAllocating | fresh 3 @128 x6 | 67s | 40 s | as above |
| WorldFile.EmptyWorldStreamsToTheHost | fresh 42 @128 | 10s | 5 s | overlaps Chunk.StreamedChunks; one test |

### Sandbox candidates

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Chunk.OneEditedCellMarksOnlyItsChunk | Gen 42 x2 @256 fresh | 149s | 20 s | dirty-chunk rule; a 24-cell sandbox does |
| Chunk.StreamedChunksRebuildTheHostWorld | Gen 42, 43 @256 fresh | 209s | 20 s | streaming rule; sandbox world; merge with WorldFile.EmptyWorldStreamsToTheHost |

### Keep

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| FineGrid.FourKCellsPlaceFeaturesOnTheGrid | 12 fine4k worlds @256 (4096 m cells) | 182s | 150 s | fine-grid placement is real output; 12 seeds to 2 |
| WorldFile.BakedWorldLoadsBackStable | fresh 42, 101 @256 | 112s | 10 s | bake format; one seed is enough |
| WorldFile.ContentHashIgnoresLineEndingsAndSeparatesFiles | unit | 0s | - | unit |
| WorldFile.EmptyChecksumsMatchAnEmptyWorld | unit | 0s | - | unit |
| CarvedMesh.SkipPathMatchesFullPathInLabyrinthChunks | Labyrinth pin 2 @256 | 10s | - | mesh paths on real cave geometry; shared world |
| CarvedMesh.RowSlabsMatchOneSequentialPassInLabyrinthChunks | Labyrinth pin 2 | 12s | - | as above |
| CarvedMesh.FaceSimplifyKeepsOutlineAndClosure | Labyrinth pin 2 | 2s | - | as above |
| CarvedMesh.FaceSimplifyLeavesNoBladesOnOverhangs | placed 5 @512 | 14s | - | real overhangs; world shared with GameScale |
| CarvedMesh.FaceSimplifyIsTheSameFarFromTheOrigin | unit | 0.1s | - | unit |
| CarvedMesh.TileBordersMeetOnTheSurfaceWhereAFaceMissesTheBorderPlane | Labyrinth pin 2 | 24s | - | shared world |
| CarvedMesh.SteepTileBordersStaySmoothWhateverTheEditCount | Labyrinth pin 2 | 19s | - | shared world |
| CarvedMesh.EditsPickedPerCellMatchTheWholeList | Labyrinth pin 2 | 3s | - | shared world |
| CarvedMesh.CaveRockHasNoJumpBetweenItsBeds | Labyrinth pin 2 | 0.8s | - | shared world |

### Keep: unit tests, no world

- CameraBoom: OpenGroundGivesFullBoom, OverhangPullsBoomIn
- Chunk: CoarseClimateInterpolatesBetweenNodes
- LodStitch: CellTargetMatchesTheWholeEditList
- SurfaceNets: AdjacentChunksCloseEveryEdge, EditedPathMatchesGeneralUnderDeepGround, EditedPathMatchesGeneralWithCarveAndAdd, FlatGroundFacesUp, HeightfieldPathMatchesGeneralOnRoughFields

## Objects


### Redundant

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Object.ObjectsStayInTheirBiomes | Default | 25s | 10 s | biome membership is in the sweep objects group |

### Mergeable

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Object.ObjectPlacementIsDeterministicAndVaried | EveryKind pin 1 + fresh field | 102s | 20 s | determinism half repeats CachedWorldsMatchFresh's placement compare; keep the variety half on the cached field |
| Object.BouldersLeaveNoFootGapAt2048 | placed 3 @2048 | 191s | - | move to the single 2048 world (saving counted under Caves/Discoveries) |

### Keep

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Object.TorsAndHoodoosStandAsSolidAdds | Default | 0.3s | - | output |
| Object.TorBasesSitWholeOnGroundAndAPieceOverASlopeFails | Default | 0.3s | - | output plus mutation |
| Object.ButtesOnSeed2At1024StandAsFlatToppedSolidOnDryAridGround | placed 2 @1024 | 1s | - | output; world shared with Cenotes and RoadTunnel |
| Object.CenotesOnSeed2At1024DropToWalkablePools | placed 2 @1024 | 1s | - | output; shared world |
| Object.SeaStacksStandInSeaAcrossSeaLevelWithAnOpenArch | Get 13 | 25s (17s alone) | - | output |
| Object.SlotCanyonsWalkFromMouthToHead | SlotCanyon pin 3 | 19s | - | output |
| Object.LargeBouldersBecomeSolidEditsAndSmallOnesStayObjects | Get 13 | 21s | - | output |
| Object.TalusGathersAtCliffFeetAndDryOrWetLandStaysSparse | placed 5 @512 | 33s | - | output; shared 5@512 |
| Object.RiverBanksGrowReedsBarsDriftAndWetStones | Default | 8s | - | output |
| Object.EveryGroundPieceLeavesAContactStamp | content | 0.3s | - | rule over content |
| DensityBudget.DoubleDensityDoublesScatterAndBarelyMovesStructures | placed 14 | 71s | - | budget on a real world |
| Foliage.UndergrowthPlacesInDefaultWorld | Default | 27s | - | output |
| ObjectRegion.RegionsHoldTheirChunkColumnsAndCollideOnlyWhileResident | Get 13 | 18s | - | runtime regions |
| PlantSoil.ForestZonesFollowRockAndFloodplains | World 13 | 0.2s | - | cheap |
| Weathering.WeatherCodesDecodeAndSeaIsSalt | Default | 0s | - | cheap |

### Keep: unit tests, no world

- Detail: CappedCascadesKeepTheNearSplitAndMeetTheTexelBudget, CascadeSplitsAreTwoWithGeometricMidSplit, CastersPastTheCappedRangeMoveToTheFarMap, CreatureShadowsUseTheObjectHysteresis, DecideAnswersEachTierBySize, DecideDropsShadowsOnceGeometryIsGone, DecideHoldsShadowTiersWithHysteresis, DecisionsHoldWithinTheirSlack, HighQualityEasesAboveReferenceLines, HoldsAndCrossfade, KindAndCreatureRulesComeFromContent, NarrowerViewLooksBigger, NeverRulesStayAtTheLastTier, PixelsMatchTheOldScreenFractions, QualityScalesEveryAnswer, QualityShrinksTerrainError, ReferencePixelsMatchTheReferenceView, RoundedCrossfadeHoldsWithinItsSlack, ScaledMovesBoundaries, ShadowMapTexelGrowsPerCascadeAndShrinksWithResolution, ShadowReachInvertsTheShadowThresholds, ShadowSpanCoversEveryCasterFromContent, ShadowsStopOnlyUnderAboutOneTexelWithHysteresis, SnapRangeStepsAndHolds
- LightBudget: CapsHoldAndLightsStepDownInsteadOfVanishing, HeldTiersAreStickyAgainstSmallReshuffles, ImportanceScalesTheRankingAndScreenSizeLimitsTheTier, NoCapsLeavesEveryLightAtItsScreenSizeTier, SwapsCrossfadeAndNeverExceedTheCapMidFade, TopKRankingMatchesRepeatedBestScans
- Object: DungeonRoomsLightFewTorchesThroughTheFireEmitter, FirePitsCarryOneLightThatCampsAndHermitagesInherit, FoliageMeshesFitUnitBoundsAndCarryLeafAndWindData, FullyThinnedLeafCardsLandOnTheNextLodCards, KitSweptAndLensShapesMeshClosedWithSaneBounds, MalformedTownBlueprintsAreRejected, MeshBakeReadsBackWhatWasBuiltAndRejectsOtherCode, ObjectColorsComeFromTheMaterialLibrary, ObjectContentLoadsWithKindPolicyAndPartOverrides, ObjectContentMatchesSchema, ObjectMeshesHaveFallingLodsAndAreSeeded, PartEndsAreValidatedPerShape, RockTakesItsSurfaceFromItsHostOrNamesItsOwn, RootedLogsCarryPlateAndPitAndSawnEndsStayFlat, WalkingStepsOntoLowRocksAndStopsAtTallOnes, WoodMeshesFallByLodFaceOutwardAndCarryTones
- ObjectRegion: RegionReachComesFromScreenSizeAndFreesWithHysteresis, RegionsMatchAStableCellSortWhateverWasBuiltBefore

### Already moved by b/test-sandbox (not listed above)

PlaceIntoMatchesCachedAndFreshPlacement, ConcurrentChunksComputeOnceAndAgree, ConcurrentSitesComputeOnceAndAgree, InteractiveRemovalIsValidatedRecordedPerChunkAndClearsColumns, ChunkOfMatchesChunkFilteredByDef

## Roads


### Mergeable

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Road.BridgesRefuseDryAndOverlongSpans | Get 13 | 5s | - | two bridge tests on one field; one test |
| Road.BridgesStandAtLeastTheSpacingApartUnlessTheyShareACrossing | Get 13 | 4s | - | as above |

### Keep

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Road.RoadsLinkTownsAndPassTheCheck | Get 13 | 38s | - | link presence is output; its check call repeats the sweep roads group (drop that line) |
| Road.EveryRoadClassHasASurfaceAndBadProfilesFail | content | 0s | - | content |
| Road.RoadsAreDeterministicAndMatchThePlacedWorld | Default | 20s | - | determinism of the road pass |
| Road.RoadChunkFilterKeepsEveryObjectOnARoadAndOnlyRealObjects | Default | 57s | - | filter path |
| Road.SteepPathsGetGradeStepsWithinRiseAndSpacingLimits | Get 13 | 15s | - | output |
| Road.RoadTunnelsAreWalkableAndMeetTheirRoads | RoadTunnel pin 2 @1024 | 0.7s | - | output; shares 2@1024 |

## Rock


### Mergeable

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Slab.PlacedSlabsPassTheirCheck | placed 1 @512 | 4s | - | four tests on 1@512 for small asserts; one test |
| Slab.PlacedSlabsMeshTheSameOnEveryPath | placed 1 @512 | 4s | - | as above |
| Slab.FallenBlocksRestAtTheFoot | placed 1 @512 | 67s (25s alone) | 10 s | as above |
| Slab.NoRockHangsLooseBetweenTheCuts | placed 1 @512 | 37s | 10 s | as above |

### Keep

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Slab.ColumnSamplesMatchPointSamples | small | 3s | - | sampling rule |

### Keep: unit tests, no world

- BoulderNormal: SteepBoulderFacesKeepSteepNormals
- EditGrid: ATileMeshesEveryEditItsBorderGradientsRead, CellListMatchesFullListForWalk, NearFindsEveryOverlapInOrder, SmallBouldersFadeKeepingTheirTop
- Slab: BedThatNeverFailedStaysWhole, BrokenCornersOnlyMoveTheirOwnCorner, JointsMoveBetweenBeds, OldBreaksWearBackAndFreshOnesStayCrisp, PackedStackKeepsItsHeightsAndSetbacks, SlabsLeaveLedgesAndOverhangs

## Sky


### Keep: unit tests, no world

- Sky: BadSkyIsRejected, CloudsDriftDownwindAndWrapSmoothly, FullMoonIsTheDefaultNight, GoodSkyWithCloudsLoads, HourFollowsTheClock, IlluminationFollowsThePhase, LightFadesThroughTheSwitch, MiddayMatchesTheFixedSun, NewMoonNightsAreNearlyBlack, NightHandsTheLightToTheMoon, NightSkyStaysDarkAndDuskGlowsTowardTheSun, OvercastFollowsCoverAndRain, SkyContentMatchesSchema, SnowWhereColdRainWhereWarm, WeatherIsSharedSmoothAndInRange, WeatherPicksEachLayersCover, WindRisesWithStormAndDriftsSmoothly

## Terrain


### Redundant

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| World.TwentySeedsPassEveryCheck | placed 101-120 @256 | - | - | Sweep category, not in check; duplicates the check.sh sweep on more seeds. Delete or leave as manual scan |
| World.SameSeedSameWorld | Fresh 42 x2, 43 @256 | 199s | 30 s | TestWorlds.CachedWorldsMatchFreshGenerationBitForBit plus Chunk.SameSeedSameChecksums already prove determinism |

### Mergeable

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| World.FingerprintCoversSketchAndBiomeIds | Fresh 42 @256 | 40s | 10 s | fold into CachedWorldsMatchFresh and reuse its fresh world |
| World.ColdSeedsRaiseMorainesWithKettlePonds | World 1-20 @256 | 119s | 70 s | one loop with RainShadows and Deltas over 3 pinned seeds (seeds-not-coverage) |
| World.MountainsCastRainShadows | World 1-20 @256 | 230s | 50 s | same 20 worlds as Moraines; merge and pin |
| World.SomeLargeRiversSplitIntoDeltas | World 1-20 + Fresh @256 | 196s | 30 s | same loop; CheckDeltas is in the sweep hydrology group; mutate a copy of the cached world instead of Fresh |
| World.EditedSketchRoundTripsToSameWorld | Cfg 9 x2 @256 fresh | 91s | 10 s | same Cfg(9) as SketchMatchesItsSchema; one build |

### Sandbox candidates

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| World.SketchMatchesItsSchema | Cfg 9 @256 fresh | 120s | 10 s | needs only the sketch, not a world; build the sketch alone |
| World.AuthoredEditsAreHonoured | Cfg 11 @256 fresh | 76s | 10 s | authored-edit rule; Sandbox runs WorldGenerator.Authored at 24 cells |
| World.TerrainStageSkipsClimateAndBiomes | Cfg 5 @256 fresh | 61s (11s alone) | 10 s | stage-flag rule; any small world shows it |
| World.ConditionalBiomesFollowTheirConditions | Cfg 3 @256 fresh, 26 C | 57s | 10 s | biome-condition rule on a small authored world |
| Dune.DesertGrowsDuneFieldsThatPassChecks | custom low-relief 1 @256, cached | 138s | 120 s | dunes on a flat desert sandbox; the custom world is built only for this |

### Keep

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| World.GameScaleWorldPlacesFeaturesAndPassesChecks | placed 5 @512 | 127s | 30 s | keep the edit-kind presence asserts; its WorldChecks.Run part repeats sweep 512 (drop it) |
| World.DrySeedsGrowRimLips | placed 16-45 @256 | 4s | 500 s | generation output, but 30 placed worlds only to count lips; pin 2 seeds. Most of seeds 18-45 exist only for this test |
| World.WorldsHaveRiversLakesAndMountains | Default | 0s | - | generation output |
| World.StrataBandsFollowThickness | Default | 1s | - | cheap, uses Default |
| World.SplitFallsKeepOrderedLipRunsInsideTheirSheet | World 14 @256 | 0s | - | generation output |
| World.StackedFallPoolsReachingTheLipAboveCount | unit | 0s | - | unit |
| BiomeBorder.ColourAndPlacementAgree | World 13 | 0.1s | - | cheap, cached |
| BiomeBorder.VariantsVaryAndSurviveTheWorldFile | World 13 | 0.3s | - | cheap, cached |
| BiomeBorder.VariantZonesLookDistinct | content only | 0s | - | content check |
| GroundBake.StoredGroundMatchesTheLiveStage | Default | 0.4s | - | bake round trip |
| GroundBake.AdoptedCachesPlaceTheSameObjects | World 13 | 9s | - | cache adoption path |
| GroundBake.CorruptPackedChunkFallsBackToLivePlacement | World 13 | 8s | - | fallback path |
| GroundBake.CorruptChunksOrGroundAreRejected | Default materials | 0.2s | - | validation |

### Keep: unit tests, no world

- BiomeBorder: DiagonalBorderIsStraight, ShaderWarpMatchesTheWorldSample, WarpIsSmoothAndBounded
- ErosionClimate: AridCellsErodeLessAndHoldSteeperSlopes
- World: BiomeContentLoads, BiomeContentMatchesSchema, MalformedSketchIsRejected, MaterialContentMatchesSchema, WorldLibraryHasNoEngineOrFileDependencies

## Tools


### Keep

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| TestWorlds.DefaultHasCavesRiversTownInnDungeonAndMine | placed 4 + Labyrinth | 42s | - | guards the fixture worlds |
| TestWorlds.CachedWorldsMatchFreshGenerationBitForBit | Fresh 13 @256 + placement | 167s | - | the one determinism test; absorb SameSeed, Fingerprint, WaterBlock |
| BuildMemory.Probe | Fresh 13 (manual) | 0s | - | manual probe |
| Lint.RepoPassesLint | repo scan | 22s | - | not a world test |

### Keep: unit tests, no world

- BuildMemory: CleanPeaksReserveTheirPeakPlusAFifth, GrowthIsFlaggedOnlyPastAFifthOverThePreviousProbe, OverlappedReadingsAreDroppedAndOnlyTheProbeMovesTheTrend, ReserveCoversTheLargerOfCleanAndProbePeaks
- Lint: AllowListSilencesACopy, AllowListSilencesALeftJob, AllowListSilencesALeftTask, AllowListSilencesAMainThreadLoop, AllowListSilencesAManagedComponent, AllowListSilencesAMember, AllowListSilencesAStructuralChange, CompleteReasonsMustSayHowOften, CopyOfASharedHelperIsAProblemOnlyInTheCopy, EntryPointsAndOverloadsInOneFileAreFine, FlagsBuiltInColours, FlagsManagedComponents, FlagsMetreDistanceThresholds, FlagsPrivateDetail, FlagsSiteFitConstantsOutsideContent, FlagsVagueCopyReasons, FlagsVagueMainThreadReasons, FlagsVagueMonoBehaviourReasons, FlagsVagueSystemReasons, FunctionDefinedInTwoShaderFilesIsAProblem, LiquidNameDeclaredOutsideLiquidIsAProblem, LiquidNamesInUseAreFine, LiquidReaderNeedsTheCaveAndFogHeaders, MissingKitFunctionIsAProblem, OnDestroy, OnDestroy, OnDestroy, OnDestroy, OnUpdate, OnUpdate, OnUpdate, OnUpdate, OnUpdate, OnUpdate, OnUpdate, OnlyDetailCodeIsChecked, OnlyRuntimeCodeGetsEcsChecks, PrivateNoiseNeedsAReason, ShadowPassCopyIsAProblem, ShadowPassIsSkipped, SharedAllowListSilencesADuplicate, SharedConstantOutsideCommonIsAProblem, SweepImpactCoversEveryWorldFile
- Math: EdgeCases, ExpMatchesMath, GoldenBits, LogMatchesMath, PowMatchesMath, WorldSourceUsesOnlyFMathTranscendentals
- PoolSize: EmptyPoolsTrimAtOnceAndShrunkPoolsWait, TrimmedPoolsDoNotTrimAgainUntilTheyShrinkFurther
- RuntimeParity: UnityBuildGeneratesTheCliWorld
- TestImpact: EveryTestClassHasKnownAreaTags, MapAreasAreKnownAndCoverEveryTaggedArea, MapNamesRealFilesAndHasAFallback, TimeBudgetNamesRealTestsWithReasons

## Towns


### Mergeable

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Household.EveryTownHomeHoldsOneConsistentHousehold | Get 13 | 29s (18s alone) | 15 s | same households as HouseholdName; build them once |
| HouseholdName.HouseholdsCarryCultureNamesAndOwnedJobs | Get 13 | 84s (18s alone) | - | as above |
| Structure.PlacedStructuresSitLevelOnTheirSeats | Get 13 | 51s | 5 s | same seat check as Inn.InnsPlaceLevelInTheTestWorld |
| Inn.InnsPlaceLevelInTheTestWorld | Get 13 | 5s | - | as above |
| Shed.ShedWorldPlacesTheSameObjects | Default, shed | 86s (20s alone) | 10 s | three tests shed the same Default world; shed once |
| Shed.ReleasedWorldReadsTheSameGround | Default, shed | 3s | - | as above |
| Shed.PackRefusesAShedWorld | Default, shed | 0.7s | - | as above |

### Sandbox candidates

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Town.RoadStepsAreNotLevelPlots | placed 17 @256 | 5s | 20 s | plot rule; seed 17 is built only for this |
| Stair.SteppedSegmentsGetTreadsThatSitOnTheGround | Get 12 @256 | 91s (34s alone) | 30 s | tread rule; a sandbox lane on a slope (Town preset) |

### Keep

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| Town.TownsPlaceTheirSitesAndPassTheCheck | Get 13 | 92s | - | presence; its check part is the sweep sites/work groups (drop that line) |
| Town.EachTownRaisesOneLandmarkOnHighCentralCivicGround | Get 3 | 22s | - | output |
| Town.MinesRaiseSiteQualityAndTownsRecordTheirResource | MineTown pin 4 | 10s | - | output |
| Town.HighGroundAndFertileSoilBecomeTownReasons | Get 7 | 2s | - | output |
| Town.DistrictsFollowTheLand | Get 2 | 12s | - | output |
| Town.CraftQuarterTakesTheSmithyAndAWedgeOfPlots | Get 1 | 3s | - | output |
| Town.HarbourQuarterTakesTheWaterSide | HarbourAndDryTown pin 2 | 12s | - | output |
| Town.HillsideHousesStandInRows | HillsideRows pin 14 | 17s | - | output |
| Town.OutlineFollowsShortenedRaysAndWallsSkipClosedSides | unit | 0s | - | unit |
| TownWorks.RiverTownsGetAMillAndCoastTownsAQuay | Get 1 | 9s | - | output |
| TownWorks.DryFarmTownsGetAWindmillAndAdobeTownsAGin | Windmill pin 12, Gin pin 6 | 125s | - | output |
| TownWorks.WorksFollowTheTownResourceAndStyle | unit | 0s | - | unit |
| Stair.StairWallsRunUnbrokenAlongDeepSidesAndNeverFloat | StairWalls pin 3 | 20s | - | output |
| TollHouse.RiverTownBridgesGetATollHouseBesideTheRoad | TollHouse pin 2 | 68s | - | output |
| Structure.GroundPartsExtendABuriedSkirt | small | 10s | - | rule |
| Inn.BuiltMeshesAreDeterministicFallPerTierAndStayInBounds | unit | 5s | - | unit |
| People.TownsGetOneCapitalOnePrimaryPerPeopleAndMixes | Get 13 | 4s | - | output |
| People.PeoplesLoadWithEveryHabitatAndMatchTheSchema | content | 0s | - | content |
| PadWork.FillEdgesAreWalledAndTheCheckFailsWithoutWalls | Default | - | - | output plus mutation |
| PadWork.PlotWithoutABuildingGetsTheSameEdges | Default | 23s | - | output |
| BuildingStyles.EveryStyledHouseAndTownBuildingBuildsGroundedWithADoor | unit | 9s | - | unit |

### Keep: unit tests, no world

- BuildingStyles: BiomesPickStylesAndVariantsRoundTrip, InnsTakeTheirStyle, RolesWidenWithTier, RoofTimbersStayUnderTheRoof, StyleDataRejectsSharedBiomesAndMissingKits, StylesAndRolesLookDifferent
- Inn: EveryHouseVariantStaysInBoundsAndDiffers, FallenTreeFloorAndTrunkHoldWalkersAtMeshHeight, FallenTreeHollowLetsWalkersThroughButNotAcross, InnFarTierIsOneMergedShellAndSeamsDarken, InnWallsBlockWalkersButTheDoorLetsThemIn, SiteKeepsTheInnPartWhereTheYardExpectsIt
- PadWork: EachUseNamesExactlyOneValidVariant, EveryVariantBuilds, GroundOffsetPicksCutOrFillSides, HeightAndSoilPickTheTreatment, ScarFollowsCoverAndTurnsToRockBelowTheSoil
- Stair: EveryGradeStepVariantBuilds, EveryStairVariantBuilds, LaneCrossFaultCatchesCrossingsAndPlots
- Structure: StructureColumnsCoverThePiecesInsideTheFootprint, StructureMeshesMergePiecesPerTierAndStayInBounds, StructureRulesAreValidated, WallsBlockWalkersThroughSharedColumns

### Already moved by b/test-sandbox (not listed above)

HillsideLanesWindAcrossTheSlope, HouseDoorsFaceTheLane, NeighbourHousesDrawDifferentKitsFromOneFamily, SlopingTownsLevelTheirFieldsAndGardens, TownsAreDeterministicAcrossFields

## Water


### Mergeable

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| WaterBlock.FeatureIndexAnswersEveryCellLikeTheGrids | Fresh 13 @256 | 108s | 15 s | never mutates; use cached World(13) or share CachedWorldsMatchFresh's fresh build |

### Keep

| Test | World | Time | Est. save | Why |
|---|---|---|---|---|
| WaterQuery.SamplesEachLiquidKindOnDefault | placed 5 @256 | 19s | - | needs every liquid kind; shared world |
| WaterQuery.CpuSwellMatchesShaderSwell | unit | 5s | - | unit |

### Keep: unit tests, no world

- LakeSilt: ADryWallStandingInDeepWaterIsCaught, SiltSpreadsOverThePoolBedAndKeepsItsLoad
- WaterQuery: MeshBuilderReadsTheQueryLifts
- WaterSwell: ContinuousInSpaceAndTime, CrestSpeedStaysNearlyConstantToTheShore, DeterministicAndBounded, FineSwellThresholdSitsBelowShaderGate, LiquidShaderConstantsMatchWaterSwell, OpenSwellHasNarrowCrestsAndBroadTroughs, PeakAmplitudeBoundsLakeLift, ShoreCrestsRunParallelToTheShore, ShoreSlopeMatchesFiniteDifferenceAcrossTheBand, ShoreWavesMoveTowardTheShore, SlopeMatchesFiniteDifferenceInOpenWater, TrainsRunLongestFirstWithUnitHeadings, ZeroOnDryGround
