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
   the rock's bulk hardness averaged with the neighbouring cells, since a wave
   scours a wider patch than one block; wearing cell by cell left ripples. The
   sand budget not kept on the beach settles on the shelf.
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
   CoastSeed and the near-coast stream. Part 2 (pending, b/coast-stacks):
   stacks and arches from the cells the heap clear leaves standing, placed
   with the world check's clearance; retires the sea-stack stamp.
5. **Shore drift** (done, GV 484). `ShoreDrift` runs in the fine steps, after
   uplift. Supply is a share of the sediment each river brings to the sea and of
   the rock each sea block sheds. It collects in 90 m coast reaches, and waves
   pass it between neighbouring reaches: exposed reaches lose a little, gravel
   grinds toward sand. Shelter (land share around the reach at two scales) sets
   how wide a beach a reach can hold, up to 240 m; the sand that arrives sets how
   much of that is filled. Sand builds the shore out, forms a berm at 1.5% (sand)
   to 5% (gravel) grade and an apron offshore, and drapes low ground within reach
   of the swash. Exposed headlands hold none and stay rock. Before it, about
   575 km3 of river load left the world at the coast on seed 11 at 512 and
   nothing moved along the shore. Material, growth line and the client's shore
   texture read the resting grade (`WaterQuery.Sand`) instead of height and
   distance alone. Every plant that needs soil asks one growth rule
   (`WaterQuery.Grows`): sand, gravel and bare rock near the sea stay clear up
   to about 2 m, silt grows as before. The ground under them follows the same
   answer (`WaterQuery.Wash`): sand where the deposit is sand, `shore.gravel`
   elsewhere, so no turf is drawn at the water. Notches cut before the sand came stay in the cliff
   behind the beach, seated from the beach instead of the water. Nothing new is
   stored: the deposit is `Rest` and `Loose`.
7. **Wave retreat independent of cell size** (done, GV 530). Two causes made the
   45 m and 22.5 m stages of the erosion ladder cut three times as much coast as
   a run at 11.25 m alone. The beach gate read the mean height of the shore
   cell, which grows with the cell, so a wide cell never counted as a beach: it
   now reads the height at `ShoreM` (3 m) from the waterline. And a 400 m
   cluster handed its whole notch to every 100 m block along its shore when the
   next stage split it, although waves cut it at one place: each unit now keeps
   the cell its notch was cut at (`site`), and only the unit holding that place
   inherits the notch. Left: within 10 My a cluster still retreats far less
   than a block, and its banked notch is released at the first finer stage.
