# District roles

A district is a group of blocks with one job. Districts are what make a large settlement legible: from a hill you should be able to point at the harbour, the market and the keep.

The first slices (market, residential, farm, craft and harbour labels, civic roles by land) are described under Implemented below; everything else here is design.

## Roles

| Role | What stands there | Density | Plots |
|---|---|---|---|
| Market | Market square, stalls, inn, counting house, the well | high | narrow, deep, shared walls |
| Harbour | Quay, warehouses, boat sheds, net racks, a tavern | medium | large warehouse plots at the water, small behind |
| Craft | Smithy, workshops, tannery, mill, smelter | medium | wide with yards |
| Residential | Houses | medium | regular |
| Wealthy | Large houses, walled gardens | low | large |
| Temple or keep | The seat of power and its forecourt; usually the landmark plot | low | few, large |
| Slum | Small, poor houses, lean-tos | very high | tiny, irregular |
| Farm fringe | Farmsteads, barns, paddocks, orchards | very low | large, outside the wall |
| Gate suburb | Inn, stables, carters' yards outside a gate | low | along the road |

Wealthy and gate suburb are the two additions to the brief's list. Wealthy gives the capital its upslope contrast; gate suburb is what makes a walled town feel as if it has outgrown its wall.

## Siting rules

One rule per role, the same in every type. A type changes which roles are present and how big, not where a role likes to sit.

| Role | Sits | Avoids |
|---|---|---|
| Market | Where the most streets meet; the flattest ground in town; on the spine | steep ground |
| Harbour | On the water edge with the calmest, deepest water in reach; always touches the market or joins it by the spine | exposed shore |
| Craft | Downstream and downwind of the market; on running water when the craft needs it; near the gate its raw material arrives through | upslope of wealthy or temple |
| Residential | Fills what remains inside the wall, nearest the market first | |
| Wealthy | Higher than the market, upwind, with a view; between the market and the keep | harbour, craft, slum |
| Temple or keep | The highest or most defensible ground in the footprint: hilltop, spur, river bend, cliff edge | low wet ground |
| Slum | Lowest, wettest or steepest leftover ground; against the wall, beside harbour or craft | wealthy, temple or keep |
| Farm fringe | Outside the wall on flat and gentle ground, along outgoing roads | steep ground |
| Gate suburb | Outside the busiest gate, strung along the road | |

Order of claiming: landmark plot, temple or keep, market, harbour, craft, wealthy, residential, slum, then fringe and suburb outside. Earlier roles get first pick of ground.

Measured with what exists: relief on a 150 m ring, slope class at the block, distance to river and sea as `SiteQuality` already reads them, height relative to the town centre. Upwind and downstream need a wind direction and river flow direction per town; flow is known from hydrology, a prevailing wind would have to be chosen (see open questions).

## Districts by tier

| Tier | Buildings (stage 4 target) | Districts |
|---|---|---|
| Hamlet | 2-6 | none: farm fringe only |
| Village | 8-15 | none named; a green or well square, farm fringe |
| Town | 40-60 | market, residential, plus one resource district (harbour or craft), farm fringe |
| Large town | 100-150 | market, resource district, craft, residential, temple or keep, farm fringe, gate suburb |
| City | 250-400 | all of the above plus wealthy and slum; two residential |
| Capital | 600-1000 | every role; two markets, several residential, both temple and keep |

Tiers today are hamlet, village, town and city. Large town and capital are new tiers that arrive with stages 2 and 4 in `README.md`.

## Rules that keep districts readable

1. A district is contiguous.
2. Each district has one square or one landmark-like building that anchors it.
3. Building role weights, plot sizes and the style narrowing (see `styles.md`) differ by district, so the grain changes when you cross a street.
4. District edges are streets, water or walls, never a line through a block.
5. A role that finds no valid ground is dropped; the town is not forced to have it.

## Open questions

1. Should there be a prevailing wind per map so "upwind" has meaning, or is "upslope" enough?
2. Is a slum wanted at all, given the tone of the game?
3. Should hamlets and villages stay districtless, or get a named green or yard as a single small district?

## Implemented

Roadmap row 34, slice 1. Code: `Towns.cs` (`TownDistricts`, `DistrictAt`, `SiteRoles`), data: `TownDistrict` in `ObjectDefs.cs` and the `districts` blocks in `content/objects.json`.

### District per member and plot

`TownPlan.MemberDistricts` and `TownPlan.PlotDistricts` give an index into the town's `Districts` list. Each one comes from where the thing stands:

- Within the market reach of the centre: market. The reach is `PlazaM + LaneWidthM/2 + SetbackM + YardM`. All lanes start at the centre, so the centre is the main crossroads.
- Outside `TownRadius`: farm, when the town has a farm district.
- Inside the harbour quarter (below): harbour; else inside the craft quarter: craft.
- Anywhere else: residential.
- If the preferred district does not fit the member's site place (`TownDistrict.Fits`), the first district that does fit is used. So a house on a lane is always residential, craft or harbour, and a well, inn or stall is always market.
- Fences belong to the farm district. Walls belong to no district (-1).
- A plot takes the district of the house it pads.

### Craft quarter

Roadmap row 35, slice 2. Code: `Quarters` and `InCraftQuarter` in `Towns.cs`, `TownPlan.CraftFrom`/`CraftArc`, data: the `craft` district with `arc` (sectors of 16) in town (4) and city (5).

- `Quarters` runs after `StyleTown`, before `SiteRoles`. After the harbour (below) it picks one contiguous wedge of `arc` sectors of the town plan. No RNG.
- Each sector is scored at the middle of the residential ring: +1 within `WaterM` of a river or lake, minus its height across the town's relief. The wedge with the best sum wins, so it is the low, wet side (low ground near water stands in for downstream).
- The wedge must hold at least one town-building slot in the residential ring, and must not hold the landmark's sector.
- Members and plots in the wedge, between market reach and `TownRadius`, are labelled craft.
- When a town has a quarter, `SiteRoles` seats the smithy, then the workshop, first, with a strong bonus for slots in the quarter.
- `CheckTowns` fails a town whose smithy stands outside its quarter, whose quarter covers the landmark, or that labels a member craft outside the wedge.

### Harbour quarter

Roadmap row 35, slice 3. Code: `Quarters`, `Wedge`, `InHarbourQuarter` and `HarbourGap` in `Towns.cs`, `TownPlan.HarbourFrom`/`HarbourArc`, data: the `harbour` district with `arc` in hamlet and village (2), town (3) and city (4).

- `Quarters` picks the harbour wedge first, then the craft wedge from the sectors left, so the two never share a sector.
- Each sector is measured at the outer edge of the residential ring: `HarbourGap` is the distance to the nearest sea or lake cell, from hydrology. Only sectors within `HarbourShoreM` of the shore may join; the wedge nearest the water wins. It must hold at least one house or town-building slot.
- A town with no shore in reach gets no harbour. Across seeds 1-8 and 14 at size 256, 19 of 41 towns have one.
- Members and plots in the wedge, between market reach and `TownRadius`, are labelled harbour. It uses the slots and kinds already there; the quay stays a coast work.
- `CheckTowns` fails a town whose harbour and craft wedges overlap, a town with no harbour district that has a wedge, a harbour plot outside the wedge or farther than `HarbourShoreM` past the ring from the shore, and a member labelled harbour outside the wedge.

### Civic buildings by land

`SiteRoles` runs after `StyleTown`. It keeps each town's set of town-building roles and each building's style, and only moves roles between the slots already laid out. It has no RNG. Roles take sites in this order:

1. Shrine (keep/temple): the highest ground.
2. Market, then townhouse: nearest the crossroads.
3. Smithy, then workshop (smelly trades): the outskirts and low ground, with a bonus within `WaterM` of a river or lake. Low ground near water stands in for downstream.
4. Granary: farthest from the centre, on the fringe toward the fields.

### Landmark

Roadmap row 38. Code: `SiteLandmark` in `Towns.cs`, the builder in `TownLandmark.cs`, data: the `civic` district in each town of `content/objects.json`.

- Every town has one civic district holding one `town-landmark`. It is sited before any other piece, so it gets first pick of ground. A spot where no landmark fits is dropped and the town tries its next spot.
- Candidates sit on 4 rings from the plaza edge to the town radius, 16 directions each. Score: height above the centre, plus half its height over a ring 15 m out, minus twice the deepest point where the ground cuts the line of sight from the centre (eye height 1.7 m) to 15 m above the plot. The best candidate that keeps clear of lanes and gates and passes placement wins. No RNG.
- Kind follows tier, style follows the town: a hamlet raises a belfry tower over a well-house, a village a hall with a bell tower, a town a hall with a crenellated tower, a city a keep with a corner turret and spire. Walls take the style's wall material; towers are stone, or adobe in the adobe style.
- Its top part is one merged far block, so it reads at distance as a single element. It stands up to 24 m.
- `WorldChecks.CheckTowns` fails a town with no landmark, with more than one, or with a kind that does not match its tier.
- A candidate framed by a lane gets 1 m of score, a tiebreak that never outweighs high ground (`TownPlan.Frames`): it lies ahead of a lane piece at least 12 m long, within its footprint plus a 1-in-10 widening cone, so a walker on that lane looks straight at it. This applies in either walking direction.

### Layout principles

Roadmap row 43, slice 1. How the town plan follows Lynch's five elements, and where each rule lives.

| Principle | Rule the code follows | Code | State |
|---|---|---|---|
| Paths | A main lane by layout, side lanes off it, and steep lanes wound into zigzags. On a hillside the lanes are house rows (below). All lanes share one width | `TownLanes`, `SideLanes`, `Wind`, `RowLanes` | Partial: no width tiers, no alleys |
| Nodes | The centre is the main crossroads, with the plaza ring and market square ring around it. Towns with a market square also pave a smaller square (`TownNodeM` of it) where three or more lanes meet away from the plaza; sites and lamps keep off every square, and about two in three hold a well or stall from the market kit | `LayTown`, `Junctions`, `NodeFeatures`, `TownPlan.SquareGap` | Done for towns and cities; hamlets and villages have none |
| Edges | The outline hugs the members; walls follow open sides; water and steep ground stop the town | `Outline`, `Hug`, `OutlineWall` | Edges do not split districts yet |
| Districts | Market, residential, farm, craft, harbour and civic by position; one style per town | `DistrictAt`, `StyleTown` | Partial: style does not vary by district |
| Landmarks | One per town on high, visible ground, preferring a spot that ends a lane view | `SiteLandmark`, `TownPlan.Frames` | Done for this slice |
| Trades | Smithy and workshop on outskirts, low ground and water; market and townhouse at the crossroads; granary at the fringe | `SiteRoles` | Done |
| Compact | Lanes are clipped to the houses' reach and the outline hugs the members, so there is no empty filler | `Snug`, `Hug` | Done |


### House rows

One rule, with the slope as its input. `HillAxis` fits a plane to the ground of the town core.

| Core grade | Lanes |
|---|---|
| Under `RowGrade` (8%) | The layout lanes above, unchanged |
| From `RowGrade` | Contour lanes joined by a few steep links, where they serve the town at least as well as the layout lanes |

- The town is sited and laid out with the layout lanes first. Rows are then tried in the same place, `RowDraws` (8) times, each with its own draw of the `town-rows` stream. So rows never move a town or change its tier.
- A draw is used only if it holds at least as many houses as the layout, at least as many houses per metre of lane, and at least as many houses that share a level (never under 2). Among those, the one with the most houses and shared levels for its length wins (`Rowed`). If none passes, the town keeps its layout lanes.
- The main lane follows the contour through the centre. More lanes follow above and below it. Two lanes stand one row of plots apart, or two rows back to back: the lane, its set-backs, the houses, a short stair, and the retaining wall (`RowGapM`). No lane is added where the ground is too steep for a house.
- Lanes bend with the hill every 12 m. Each row gets its own length and spacing.
- One link climbs from each lane to the next, and long rows get a second near the far end.
- `FillRows` fills one lane before it opens the next. From the centre outward, houses stand side by side on both sides of the lane, 0 to 1.5 m apart beyond the town's normal gap. Each house moves up to 4 m back from the lane to the depth where its plot can share the level of the house beside it. `LevelPlot` and `EdgeRule` then set the levels, walls and stairs as they do everywhere.
- After about one house in seven, a wider gap of up to 7 m is left for gardens, trees and links.
- Lanes, lane ends and second links that no house uses are removed.
- Where the ground is too broken for rows, so that more than 40% of their length would climb past the lane grade, the draw is dropped. `CheckTowns` fails a town whose finished rows climb for more than half their length. Links are not counted.

Limit: a plot needs ground under about 25% grade, because its walls stay within the 1.5 m pad cap. Rows stop there.

Lane lanterns keep their spacing along a whole row rather than per lane piece, and in every town none stands in front of a door, where it would block the steps.

### Not yet

- Districts do not move slots yet, and the choice between lanes and house rows is made once for the whole town core. They only label places and pick kinds within the slots that `LayTown` already made. The craft quarter has no yards or clutter of its own yet, and no tannery or smelter kinds. The harbour has no warehouses, boat sheds or net racks yet, and does not follow rivers.
