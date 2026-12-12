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
- Walled edge: a small `T` (down to 0.3 m) gives a near-vertical face. This is the edit profile only; no retaining-wall object is placed yet.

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

## House plots

`ObjectField.HousePlots` plans one plot per house whose seat points span more than `PadMinM` (0.08 m). The pad is the seat rectangle plus `PadApronM`, level at the lowest seat (where the house already stands). The edge run shrinks to keep clear of neighbouring buildings and of roads and lanes (`PadRoadM` beyond the road edge); a plot with less than `PadWallM` of run is skipped. Wild objects are kept off plots through `InTownGround`.

## Road benches

`ObjectField.BenchEdits` (`RoadBenches.cs`) cuts uphill and fills downhill along every steppable road and trail. Each segment is split into pieces of about `BenchNodeM` (8 m). A piece is wanted where the ground across the tread tilts more than `BenchFlat` (0.1) and no more than `BenchFit`, so flat ground and cliffs are left alone. `BenchFit` is the steepest cross slope whose banks still fit the cap, never above `WorldChecks.CliffSlope`. Node tops follow the ground, box-averaged over `RoadBenchSmooth` nodes for roads and `TrailBenchSmooth` for trails and clamped to the road or trail grade; the ends of each run meet the natural ground. Each piece is one pad from its node top to the next, `RoadBenchEdgeM` or `TrailBenchEdgeM` wider than the tread, with banks fitted at `BenchBank` (1.5 across to 1 up). A piece whose cut or fill passes `RoadBenchCapM` or `TrailBenchCapM`, or whose box meets an earlier edit or town plot, is dropped and the profile is redone.

- Road pads carry the segment index plus one in `P`; `PadRoad` tells them from town plots, which `PadFault` and `InTownGround` ignore. Their edges follow the shared edge rule below.
- Wild objects keep off benches and their banks through `OnBench`; grade steps read the benched ground through `BenchGround`.
- `WorldChecks.CheckRoads` (`BenchFault`): a benched sample is level across its tread within `BenchLevel`, except where another pad meets it, and at least `BenchShare` (65 %) of hillside samples sit on a level bed. Hillside samples tilt between `BenchLevel` and `BenchFit` and keep clear of water, which pads may not touch.

## Limits

- Pads mesh at the finest terrain step only; coarser levels show the natural ground (at most `PadCapM` different).
- Object placement and roads read the ground without pads, so pads never move objects.

## Edge works

Every pad edge, whether a town square, house plot, road bench or trail bench, goes through one rule in `EdgeWorks.cs`. `ObjectField.PadWork` probes the ground just past each side when the pad is made: more than `EdgeRule.WorkM` (0.5 m) below the ground marks a cut side, more than that above it a fill side (sides are -across, +across, -along, +along; cuts are bits 0-3 of `F`, fills bits 4-7, town style from bit 8 up). `D` keeps the soil depth there. `EdgeRule.Treat` then picks the treatment for each stretch from the height and the soil:

| Height at the edge | Fill | Cut |
| --- | --- | --- |
| up to `TinyM` (0.15 m) | nothing | nothing |
| up to `WorkM` | soil bank | soil scar |
| above `WorkM` | `pad-work` retaining wall | soil scar; rock face once the cut passes the soil by `RockShowM` |

- Run: a marked side keeps `PadSteepM` (0.3 m) of run; cut sides vary from that up to 1 m by noise. Other sides keep the full run.
- Walls: pieces follow the edge top, split by seeded lengths, tilt or step with a sloping bench, stack in tiers down to the ground plus a buried footing, and extend around outer corners. They stop where a road or lane crosses, where another pad holds the edge, and at door flights, which get road stair treads. The variant is the local town style: coursed stone, adobe on a stone footing, plank sheet piles or log crib.
- Cuts: `FeatureEdit.PadScar` gives the terrain how bare the face is and how much of it is rock. Rock goes through the normal rock material, so strata and relief match the natural rock; the rest shows bare soil. Existing scree objects lie at the foot of rock faces, and a few spoil heaps (variant 5) at the foot of tall soil scars.
- `WorldChecks.EdgeFault` (run from `CheckRoads`): no fill edge above `WorkM` without a wall, apart from crossings, flights and edges another pad holds, and no wall in a road or a door flight.

House plots rarely reach a wall today: `Structures.SeatM` refuses houses on ground that falls more than 0.5 m.

## Invariant

`WorldChecks.CheckTowns` (`PadFault`): the world's pad edits equal the ones the town plans ask for, no pad touches water, each plot is within `PadFlatM` (0.1 m) of level at nine points, and no pad edge runs under another town building.
