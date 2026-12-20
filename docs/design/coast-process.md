# Coast from process (ROADMAP: replace stand-in terms, group 1 Coast)

Coastlines come from the one wave process in `BlockFailure` (shared rock
hardness, fetch, blocks and `Sediment`), not from sketch masks applied after
the fact. Stand-ins are listed in docs/audits/shaping.md (b).

What exists: wave notch scaled by `RockMass.Erodible` and fetch, block failure
into a talus heap, waves clearing the heap (exposed heaps drown, sheltered ones
stay), and one row of bank wear.

## Cards

1. **Shore planation and beach deposition** (done, GV 430). Bank wear grows
   into planation: land within `ReachM` of the sea is cut toward the beach
   profile (`BeachGrade` from the waterline) at a rate set by fetch and
   hardness, so soft shores plane low and hard ones stand as cliffs. The cut
   and cleared-heap volume is the block's sand budget, which fills shore
   cells below the profile and is recorded as `Sediment.SandGrade`.
   Retires: InitialHeight beach cap, per-step beachCap clamp, heap floor at
   beach grade.
2. **Cliffs from rock, not the Cliff mask** (done, GV 445). Drop `s.Cliff` from the
   InitialHeight staircase, the sea receiver base level and the diffusion
   wall (keep `Bluff`, which is firm rock times fetch); cliff shores already
   place limestone. Then retire the coast uplift cut (Sketch CliffDepth) and
   the Cliff/Beach masks' terrain uses; masks stay only as rock placement.
   Done as: cliff shores also get a granite stock (own stream) so small
   islands keep firm waterline rock; low firm shores notch too.
3. **Eroded seabed** (done, GV 447). Waves cut the near-shore floor to wave base by
   hardness and the sand budget not kept on the beach settles on the shelf.
   Retires: Seabed profile noise, SmoothSeabed, DeepenNearShore,
   AddSeaRidges (drowned ranges come from the uplift field), OpenMouths
   (river incision to the cut base level).
4. **Coast detail.** Replace the NearField coast warp with sub-cell
   differential cut by hardness, and sea stacks and arches with blocks left
   standing by the notch (stand-alone hard blocks the heap clear leaves).
   Part 1 (done, GV 450): the waterline is cut back along the shared rock
   joints (`RockWeathering.Joints`) by up to `CutMaxM` times erodibility,
   so soft rock embays and hard rock stands as headlands; grid nodes stay
   pinned. Retires: CoastWarpCells, CoastWaveCells, CoastBandM, CoastFold,
   CoastSeed and the near-coast stream. Part 2 (done, GV 451): each land
   cell of a heap block standing alone in sea after the heap clear is a
   stand (`BlockFailure.Stands`, saved in the world file); the cell drowns
   and becomes one stack, width from block firmness, top from the cell
   height, arch toward the wave front when wide and tall enough. Sites use
   the world check's 150 m clearance; a stand that fails the site drowns.
   Retires the sea-stack stamp: shore search, cliff and relief siting,
   random clusters and their limits.
