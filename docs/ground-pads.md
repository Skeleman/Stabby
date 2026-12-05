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
Features.Pad(world, detail, plot, capM, existing, into)
```

Fill `plot` with the rectangle (`Ax..Bz`, `W`), heights (`Ay`, `By`) and edge run (`T`). The call sets shape, kind, radius and `H`, and appends the Carve and Add pair to `into`. It returns false and appends nothing when:

- the rectangle plus edge is within a cell of the map edge;
- any cell under it is not dry land (lake, river, sea, shore), so a pad never sits below water or dams a river;
- its box overlaps any edit in `existing` (caves, mouths, canyons, other pads): the earlier edit wins;
- the cut or fill would exceed `capM`.

Callers resolve pads after roads exist and pass every earlier edit as `existing`; `ObjectField.PadEdits` is the example. Pads are appended in `Features.Place`.

## House plots

`ObjectField.HousePlots` plans one plot per house whose seat points span more than `PadMinM` (0.08 m). The pad is the seat rectangle plus `PadApronM`, level at the lowest seat (where the house already stands). The edge run shrinks to keep clear of neighbouring buildings and of roads and lanes (`PadRoadM` beyond the road edge); a plot with less than `PadWallM` of run is skipped. Wild objects are kept off plots through `InTownGround`.

## Limits

- Pads mesh at the finest terrain step only; coarser levels show the natural ground (at most `PadCapM` different).
- Object placement and roads read the ground without pads, so pads never move objects.

## Pad works

`ObjectField.PadWork` probes the ground just past each pad side. A side that sits more than `PadWorkM` (0.35 m) below the ground is a cut; one more than that above it is a fill. Cuts go in bits 0-3 of `F`, fills in bits 4-7, and the town style (`TownStyle`) from bit 8 up. Sides are -across, +across, -along, +along.

- Edge run: a cut or filled side keeps `PadSteepM` (0.3 m) of run, so the change is steep and the work carries it. Other sides keep the full run.
- Fill sides get `pad-work` retaining walls (`PadWorks.cs`, kit in `PadWorkKit.cs`). Each wall is flush with the pad top at the steep run's foot, tall enough to reach the probed ground plus a buried footing. The variant is the town style: coursed stone (temperate, alpine), adobe on a stone footing, plank sheet piles (stilt), or log crib (tropical).
- Cut sides get two spoil heaps (variant 5) inside the pad edge. The terrain shades the cut face as a scar through `PadScar`, which ramps from the cover at `PadScarFromM` to full at `PadScarToM`, outside the pad on cut sides only.
- Pad works emit per chunk from the pad edits and are exempt from the seat and road checks, like bridges.

## Invariant

`WorldChecks.CheckTowns` (`PadFault`): the world's pad edits equal the ones the town plans ask for, no pad touches water, each plot is within `PadFlatM` (0.1 m) of level at nine points, and no pad edge runs under another town building.
