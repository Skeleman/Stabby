# Ground pads

One feature-edit shape, `FeatureEdit.Pad` (id 22), levels a rectangle of ground to a target height. Any feature that needs level ground (house plots now; terraces, stairs, quays, streets, camps, landmarks later) calls the same entry.

## Shape

| Field | Meaning |
|---|---|
| `Ax,Az` to `Bx,Bz` | centre line of the rectangle; its length is the pad's length |
| `W` | half width across the centre line |
| `Ay`, `By` | target height at each end; equal for a level pad, different for a ramp or strip |
| `T` | edge run in metres: the ground returns to its natural height over this distance |
| `H` | reach in metres: the largest cut or fill the pad may make, plus `PadSlackM` |

Inside the rectangle the surface is exactly the target height. Outside it the surface is the natural ground clamped to `target +- H * p / T`, where `p` is the distance from the rectangle (`FeatureEdit.PadGap`). At `p = T` the ground is untouched.

- Battered edge: a wide `T` (house plots use up to 1.5 m) gives a sloped earth bank.
- Walled edge: a small `T` (down to 0.3 m) gives a near-vertical face. Retaining walls come from the edge works below. On a side with a fill edge the bank in the solid field drops within `PadDropM`, so it ends behind the wall and does not cover its lower part; `PadGap` keeps the wider `PadSteepM` as the distance other objects stay away.

A pad is two edits: a Carve that cuts ground above the target, then an Add that fills below it. Both go at the end of the edit list, so a pad never changes how earlier features resolve.

## Calling it

```
Features.Pad(world, detail, plot, capM, existing, into, bank, stepM)
```

With `bank` 0 (house plots) `T` is the caller's. With `bank` > 0 the call fits `T` so every bank is no steeper than `bank` (rise over run): `T = (reach + PadSlackM) / bank`, iterated until the reach under the new edge stops growing.

Fill `plot` with the rectangle (`Ax..Bz`, `W`), heights (`Ay`, `By`) and edge run (`T`). The call sets shape, kind, radius and `H`, and appends the Carve and Add pair to `into`. It returns false and appends nothing when:

- the rectangle plus edge is within a cell of the map edge;
- any cell under it is not dry land (lake, river, sea, shore), so a pad never sits below water or dams a river;
- its box overlaps any edit in `existing` (caves, mouths, canyons, other pads): the earlier edit wins;
- the cut or fill would exceed `capM`.

Callers resolve pads after roads exist and pass every earlier edit as `existing`; `ObjectField.PadEdits` is the example. Pads are appended in `Features.Place`.

## Levelled plots

A plot of land owns its edges; a building on it just sits on flat ground with its ordinary base. `ObjectField.LevelPlot` is the one call: rectangle (`Ax..Bz`, `W`), level (`Ay`, `By`), edge run (`T`), clearance from roads and wall style in, pad and edge works out. It needs no building: town fields and gardens use it too (below), and `PadWorkTests.PlotWithoutABuildingGetsTheSameEdges` covers the bare call.

`ObjectField.BuildingPlots` (`Terraces.cs`) plans one plot for every town house, town building and landmark whose seat points span more than `PadMinM` (0.08 m):

- Start: the seat rectangle plus `PadApronM`. The level is the middle of the ground's range, held within what the door can reach (`PlotRange`: at most `DoorSunkM` below the ground outside the door, at most a short flight above it) and within `PadCapM`.
- Shared terraces: two plots, at least one of them grown, within twice `PlotJoinM` (5 m) of each other and `PlotShareM` (1.2 m) in level take one level when every door still reaches it. Such plots grow towards each other up to `PlotJoinM` instead of `PlotYardM`, so a row of houses along a contour stands on one wall.
- Yard: where the ground falls more than `EdgeRule.WorkM` the plot grows `PlotYardM` (2.5 m) on each side and `PlotPorchM` (1.2 m) in front, in `PlotGrowM` steps, and stops at lanes, town walls, neighbours and the pad cap. In a tight row the wall stays close to the building. Plots on nearly flat ground do not grow.
- The edge run shrinks to keep clear of neighbours, roads and lanes (`PadRoadM` beyond the road edge). A plot that does not stand at full size falls back to its starting size; one with less than `PadWallM` of run is skipped.

Wild objects are kept off plots through `InTownGround`. Toll houses level their plot with the same call.

A building without a pad may sit on ground that falls up to `Structures.SeatM` (0.5 m). On steeper ground it is kept when a terrace fits under it (`ObjectField.Terrace`): the pad cap applies instead of `SeatM`, the pad keeps off lanes, gates, neighbours and other terraces, and the door must be reachable. A share of settlements (`TerraceShare`, stream `town-terraces`) prefers sloped sites.

### Gate footings

When every line of a town wall fails because its last gate stands on ground too steep for a pier, `GateFeet` (`TownGates.cs`) levels a small plot under each such pier with the same call: the pier's outline plus `PadApronM`, its level held within what the pier can bury or reach, marked `PadFooting`. The gate then stands at its road's height; without footings it may sink towards a low pier, but never deeper than the seat limit that placement applies. A road bed cut or filled at the gate does not move it: it stands on its piers and keeps the height its wall meets, and `GateSeatFault` checks pier depth, burial and clear height on the finished bed. It holds no building, garden or yard wall. A town whose wall stands without it gets none.

A road of full lane width leaves no room for such a footing beside a small gate. When the wall still fails on its gate, `GateBed` tries once more: the gate takes its largest size, stands at the height of its road, and each footing stops `GateBedApronM` past the pier on the road side. The road bed levels the passage and the footings hold the piers, so together they make one level bed cut into the hill, with the edge works at its sides. The caps are those of every other footing. With or without a bed, a gate is taken only where no footing moves the ground under a wall piece that stays (`FeetClear`).

### Fields and gardens

`TownGardens.cs` levels the open land of a settlement with the same call.

- Fields: a fenced field (the `fields` range of the town entry) takes one level plot where the cap allows it, with its fence on the plot and crops inside. A settlement whose lane sides hold no room searches its open ground (`HillFields`, stream `town-fields`) and falls back to a half-deep field where the slope allows no full one.
- Garden banks: where the ground falls at least as steeply as a terrace needs, up to `GardenBanks` plus two per tier stacks of `GardenStrips` (5) strips follow the contour, each about `GardenStepM` (1.6 m) above the next, with stairs between strips (stream `town-gardens`). Flat settlements get none.
- Every cultivated plot carries `PadTilled`: its level takes the tilled road class (`tilled-bed` surface in `content/objects.json`), which draws furrowed soil and drops wild grass and litter. `ObjectChecks` fails a plot without a building that is not tilled.
- Crops are existing wild shrubs and flowers of the biome (`CropShrubShare` of the plots take a shrub, which reads from farther), sown in rows (stream `town-crops`) with a path left at each stair.

`WorldChecks.CheckTowns` (`GardenFault`) asks for the fenced fields each settlement type wants and that no garden plot overlaps another plot.

## Road benches

Rule: a road, lane, street or square tilts at most `RoadTiltMost` (3 %) across, a trail at most `TrailTiltMost` (6 %). `ObjectField.BenchEdits` (`RoadBenches.cs`) makes the beds, `WorldChecks.RoadTilts` measures them.

- Chain: every segment is cut into pieces of about `BenchNodeM` (8 m) between nodes, and segments share the node where they meet, also where one ends on the side of another. A piece is wanted where the ground across the tread tilts more than `BenchWantShare` of the limit; gaps shorter than `BenchJoinM` (12 m) between wanted pieces close.
- Heights: node heights follow the ground along the road, smoothed and held to the road or trail grade. Where fixed nodes force a steeper climb, it is spread over all the pieces between them, landings included, and a bed steeper than `BedClimbMost` (1:1) is left out. Where the road grade would make a bed cut or fill too deep, that piece may climb up to `SteepClimb` instead, so it follows the ground closer. A street never jumps to that grade: all street pieces that strain between the same fixed heights steepen together by `StreetClimbStep` (5 %) a round until the climb fits (`Steepen`), so the steep part is as long and as gentle as the ground, doors and joints allow. A street bed steeper than `RoadGrade` (25 %) carries grade steps (`StepsOn`). A node stays within `BenchFillM` (1.1 m) of the low edge of the tread, so the bed moves into the hill rather than onto a tall wall. It stays clear of water beside it, within `PlotDropM` of the level at a house door it passes, and outside a town wall it only cuts, so no bed becomes a step to jump the wall from. A run ends on the natural ground.
- Joints: pieces of a bend meet on a level landing. The landings at both ends of a piece share its length, and one that reaches past a short piece carries on into the next piece (`Carry`) where the overlap would step more than `BedsApartM`, so no ramp starts under a landing. In a bend the bed starts at the landing's edge where the overlap would step more than `StreetStepMost`. Where two roads lie side by side their beds take one height. Two roads that leave a fork at a sharp angle get a node each where their beds part (`Split`), so they share one height up to that point and climb after it. A piece that is at its grade limit and keeps two beds apart may climb up to `SteepClimb` (`Closer`). Beds that still lie more than `StepRiseMax` (0.25 m) apart are not both laid: the narrower one, or of two as wide the one moved further from the ground, keeps the natural ground there (`Separate`). The bed of a street beyond a short piece is probed out to its edge against the landing it does not belong to.
- Squares: a bed on the plane that fits the ground best, its fall held to the limit, without twist.
- Run-outs (`BedRunOuts.cs`): where a bed ends and the road goes on without one, strips one stair tread wide lie across the road. Each strip leans a little more towards the fall of the ground than the one before, a half on each side of the middle, so the bed comes out level with the ground over the whole width. The strips lie outside the bed when the next piece was left out as too deep, too steep or in water (`Beyond`), so the bed keeps its level length. The first strip outside the bed is flat. Only while a stride there still rises more than `RunOutMostM` do the strips take up to `RunOutShare` of the bed itself. An end whose rise per stride is below `RunOutStepM` gets no strips. The number of strips and their bank are the ones whose largest rise per stride is smallest, measured on the surface that is walked, with the worn hollow of every trail that meets the end (`WornAt`); only the ground the run-out changes counts, less what the bare ground already rises there. A road that ends on the tread of another road without a bed runs out in the same way. Grade steps leave the run-out free, and the landing below the lowest step of a run stops where a stride down from it would be more than `BedStepMost`. The landing reaches at least a walker's radius in front of that step, unless the bank or the run below leaves no room; then the lowest steps are dropped while they stand more than `Walk.ObjectStep` over what lies in front (`FootTooHigh`). Top steps are dropped from a run while a stride up the cut bank above the last one would be more than `BedStepMost` (`BankTooSteep`), and the bank of a step stops where it would dig more than `StepRiseMax` into the bed or fill of another piece (`BankRoom`). The retaining wall of the bed steps down by `EdgeRule.WorkM` over its last `RunOutWallM` (1 m) beside a run-out, so no end stone stands higher than a stride above the ramp. Where a pad ends in the open with fill below its side, the wall turns the corner and runs `EdgeReturnM` (0.7 m) back along the end (`EdgeOpen`, `Around`), so the fill shows no open side.
- Edges: each piece is one pad, `RoadBenchEdgeM`, `LaneBenchEdgeM` or `TrailBenchEdgeM` wider than the tread, with banks at `BenchBank` (1.5 across to 1 up) and the edge works below. A low side over `EdgeRule.WorkM` or beside water stands on a `pad-work` wall.
- Left out: a piece whose cut or fill still passes `RoadBenchCapM` or `TrailBenchCapM` with the steeper climb (of neighbours that are all too deep, only the deepest goes in one round, and the rest are fitted again), or that meets water or an earlier edit such as a cave. A river counts only where its own bank comes within `RiverByM` (8 m) of the bed (`RiverBy`), not wherever the map cell that holds it reaches; in small worlds one cell is 64 m wide. Lakes and the sea are read from the cells. A joint whose landing cannot be laid takes its pieces with it, so no bed ends at a wall across the road. A piece whose run-out still rises more than `RunOutMostM` in a stride is left out too ("ends in a step"), which happens where the ground falls across the road at about 2 in 1 while a strip may lean 1 in 1 at most. A piece squeezed between doors that ask for different levels keeps its natural fall. After the beds are fitted, each door is checked against the ground the bed and its bank leave there: a bed that would strand it is held to the level the door needs, as long as that stays within the fill limits above, and left out otherwise. `BenchGaps` keeps the reason, and `Stabby.Cli road-tilt` prints the tilts and reasons per road class.
- The worn hollow of a trail stops before the tread of a wider road (`WiderRoad`), so it never dips a road bed.
- Beds are laid before town plots, so a plot keeps its own level where both touch. Stair treads are laid after the plots, so the bank of a tread stops at a plot of another level (`PlotRoom`). On a street bed the treads keep to the width of the bed and climb both sides of a crest (`StepsUp`).
- Road pads carry the segment index plus one in `P`; `PadRoad` tells them from town plots, which `PadFault` and `InTownGround` ignore.
- Wild objects keep off beds and their banks through `OnBench`. Grade steps and town goods read the ground through `BenchGround`; ring walls keep their planned height, their footings reach below any cut.
- `WorldChecks.CheckRoads` (`BenchFault`): at least `BenchShare` (95 %) of the spots on a slope lie level within the limit, and a tread that lies whole on one bed always does. Ground steeper than `CliffSlope` across is not counted. No tread has two beds more than `BedStepMost` (1 m) apart, and steps over `StepRiseMax` between beds stay under `BedStepShare` of the spots on a slope. No bed ends in a rise of more than `BedStepMost` per stride anywhere across the tread (`BedEnds`), except where the natural ground has such a ledge itself. A street bed (`StreetFaults`) that climbs more than `RoadGrade` and rises more than `Walk.ObjectStep` has steps on at least `StreetStepShare` (half) of its middle line, and two beds in one street tread meet within `StreetStepMost` (0.35 m) wherever no stair lies over the joint.

Routes are drawn by `Roads.cs`. Its search charges for climb at the middle of each step as well as the ends, and for the bed the step would need: `BedNeed` reads the ground where the bed's middle and both edges would lie and gives the deepest cut or fill as a share of the class limit (`RoadBenchCapM`, `TrailBenchCapM`). The price grows with that share (`BedFit`), and a step no bed can take (over the limit, in water or through an earlier edit) costs `NoBedCost`, so a route crosses such ground only where every other way does too. Straightening and rounding a corner use the same price: a line is kept only when its cost is within `PullClimb` of the routed line. Grade steps then fall only on the short steep stretches that are left. Rows run on through a gentle bend: `StepEnd` keeps only the room two rows need to clear each other at the joint, and the full `StepEndM` stays at forks, sharp corners and road ends. A stair too steep for its usual stone takes the shallowest one, so its rows keep up with the ground.

## Limits

- Pads mesh at the finest terrain step only; coarser levels show the natural ground (at most `PadCapM` different).
- Object placement and roads read the ground without pads; only town goods and grade steps on a road bed follow its height.

## Edge works

Every pad edge, whether a town square, house plot, road bench or trail bench, goes through one rule in `EdgeWorks.cs`. `ObjectField.PadWork` probes the ground just past each side when the pad is made: more than `EdgeRule.WorkM` (0.5 m) below the ground marks a cut side, more than that above it a fill side (sides are -across, +across, -along, +along; cuts are bits 0-3 of `F`, fills bits 4-7, town style from bit 8 up). `D` keeps the soil depth there. `EdgeRule.Treat` then picks the treatment for each stretch from the height and the soil:

| Height at the edge | Fill | Cut |
| --- | --- | --- |
| up to `TinyM` (0.15 m) | nothing | nothing |
| up to `WorkM` | soil bank | soil scar |
| above `WorkM` | `pad-work` retaining wall | soil scar; rock face once the cut passes the soil by `RockShowM` |

- Run: a fill side keeps `PadSteepM` (0.3 m) of run. A cut side adds room for its face, `PadFaceGrade` of its height up to `PadFaceMaxM`. A side with both takes the face run on the cut edit and `PadSteepM` on the fill edit. Other sides keep the full run.
- Cut faces (`FeatureEdit.CutFace`): rock breaks into beds that follow the local strata offset, each bed (`CutBedM`, 1.8 m) leaning back by a guaranteed share (`CutLean`) plus its own varying amount, with a small shift between wide joint blocks, so every cut keeps its ledges. The setback under each bed is a slope of about `CutSetM` (1.3 m), not a square shelf: a shelf thinner than a mesh cell folds the triangles into dark shards; chips and tool marks are normals, not shape. No bed stands back from the one above it, so a cut has no overhangs. Soil stands as a rough leaning bank. Pads whose cut reaches `PadFineM` mesh at 0.5 m. The terrain shader takes the face normal where a triangle turns sharply from its vertex normals, except where a tile border flattens it, so breaks read as broken rock and a trail surface never paints a steep face.
- Wear (`CutSoft`, `CutWear`, `CutToe`): every cut lip, end corner and foot is rounded in the solid field and varied along the edge by world-space noise. In rock the radius is a share of the step it rounds (`CutWornShare`); soil rounds wider. The lip rounding grows with the height above the bed and fades to nothing at both ends of the face, so the ground past the pad stays untouched and a road tread stays flat. Ledge setbacks vary over world distance, not per pad, so neighbouring road pads line up; the strata offset is stored with its dip (`Bed`, `N`, `S`), so ledges run on from one pad to the next. Where two pads' faces meet at an angle, `CutCorner` rounds the rock corner between them by up to `CutCornerM`. The rounding between cuts may take rock down to the level of the lower pad, never below it (`floor` in `Plot`). Neither the rounding nor the fin rule (`FinClose`) lowers fill that a pad laid over the cut (`Fill`, `laid`): only a later cut does, so a tread lies on its own level.
- Tilled beds keep turf on the short banks around them (`PadTurfM`, `PadTurfRimM`), so no bare strip shows at the foot of a garden wall; only a deeper cut, or one that reaches rock, goes bare. On any pad the fragment shader takes the pad's own rock share, not the slope and soil map of the natural ground, so a cut in rock stays rock and a turfed bank stays turf. Steep cut ground is sampled from the side, chosen from the triangle's own normal because the smoothed one is too flat on a short bank, so grass, soil and litter do not stretch. The normal grass grows on turfed banks up to the painted edge of a bed, but not on bare soil or rock.
- Walls (`EdgeRuns.cs`): `EdgeRunsOf` finds the stretches of a bed's edge that need holding, along fill sides and around outer corners as far as the drop goes on. `LayRuns` then turns the stretches of all beds into walls:
  - Where beds overlap or follow one another in one line, one wall serves them (`WallOnce`).
  - Ends within `WallMeetM` of each other join (`WallMeets`). A bend or corner runs both walls to their crossing point and closes there. A corner that would leave part of a bed outside the wall ends one wall against the other instead. Two parallel walls join with a short leg between them.
  - The top follows the bed's edge. Where two walls meet at different heights, the higher one turns its end back, so the top makes one level step.
  - A free end runs on into the slope until the ground beside it reaches the top (`WallRunM` at most), or turns back into the bank.
  - Each wall is laid from pieces in a few fixed lengths, every one a whole number of `WallUnitM`, with one size for the whole wall. All pieces have the same end section and courses, and no post, lean or gap at the joint. They stack in at most `EdgeTiers` tiers down to the ground plus a buried footing; a tall face takes larger pieces.
  - The object trait `joined` tells the renderer to give all pieces the same tone and to take their pattern from world position, so stones and coursing run on across a joint.
  - Walls stop where a road or lane crosses, where another pad holds the edge, and at door flights, which get road stair treads. The variant is the local town style: coursed stone, adobe on a stone footing, plank sheet piles or log crib. Stair walls use the same pieces (`LayWall`).
- Cuts: `FeatureEdit.PadScar` gives the terrain how bare the face is and how much of it is rock. It reads the depth of ground removed, so the cut floor is bare too and no turf strip is left at the foot. Rock goes through the normal rock material, so strata and colour match the natural rock, with the `cut` surface variant on top; the rest shows bare soil. Existing scree objects lie at the foot of rock faces, and a few spoil heaps (`PadSpoilVariant`) at the foot of tall soil scars. A stone's middle stays on the bed side of the cut wall, and none lies where the ground beside it falls by more than its own size (`OnCutFace`), so none perches on the lip or the face. Every draw is keyed by the place of its edge or cut, so a new cut elsewhere moves nothing.
- Surface variants (`variants` in `materials.json`, `SurfaceVariant`): a named entry that changes only pattern, normal strength, how much natural relief stays, roughness and a slight tint. Colour and layers come from the stratum or material below, so one entry serves every rock. A spot has at most one variant: the terrain vertex carries its index, and the `PadScar` rock share fades it. A new use needs an id in `SurfaceVariant.Uses` and a caller that writes the index.
- `WorldChecks.EdgeFault` (run from `CheckRoads`): no fill edge above `WorkM` without a wall, apart from crossings, flights and edges another pad holds, no wall in front of a cut (`Fronts`), no cut edge above `WorkM` whose face is left without a rock face or a soil scar (`CutFaults`), no wall in a road, in a door flight or behind the bank of its own bed (`Banked`), no wall that breaks off without running into the ground, joining the next wall or meeting a road (`BrokenEnds`), and no door that faces a drop or bank of `WorkM` or more without steps.

## Invariant

`WorldChecks.CheckTowns` (`PadFault`): the world's pad edits equal the ones the town plans ask for, no pad touches water, each plot is within `PadFlatM` (0.1 m) of level at nine points, and no pad edge runs under another town building.
