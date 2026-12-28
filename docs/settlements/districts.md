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

Every settlement, from hamlet to city, is planned by the same steps. Tier data in `content/objects.json` sets only the building count, ring radii, lane width, wall and the list of roles.

| Step | What it does | Code |
|---|---|---|
| Site | All towns are sited first. A tier is tried only where enough ground can be levelled for its buildings within the 1.5 m pad cap. Where the land is too small, the next smaller tier is tried. The smallest tier takes what fits. `Fallbacks` counts tries, short sites and dropped towns | `TownSites.cs`, `TownStreets.Reach` |
| Streets | Main streets run from the centre to one arrival per linked neighbour. Side streets and lanes follow the contour or the water. A street stops where it meets another, and goes round natural features and finds | `TownStreets.cs` |
| Quarters | The town's ground is split into quarters along the streets. A town too small for two quarters has none | `TownStreetBlocks.cs` |
| Roles | See Quarter roles below | `StreetKit.cs` `QuarterRoles` |
| Plots | Blocks between the streets are cut into plots that front a street. Each block is planned from its own key, so a change in one block leaves the others alone. The landmark claims its plot first | `TownPlots.cs`, `TownPlotHost.cs` `SeatPlots` |
| Ground | Yards, gardens, fields and the water edge | `TownGrounds.cs`, `TownGardens.cs`, `TownWaterEdge.cs` |
| Outline | The outline grows round what was built. The wall follows it, with a gate at each arrival | `TownPlotHost.cs` `Enclose`, `WallTown` |

### Quarter roles

Each role is claimed once, in this order, and only if the tier lists it. The rest are residential.

1. Market: the quarter nearest the centre.
2. Harbour: the quarter with the longest waterside street. Without one, the role is dropped.
3. Craft: the lowest quarter.
4. Civic: the highest quarter.

One quarter always stays residential. Smithy and workshop prefer craft, shrine prefers civic, granary prefers harbour, and the other town buildings prefer market. A building whose quarter has no plot for it takes one elsewhere, and is left out if none fits.

### Ids

An object in a town is named by its quarter and its plot's place in that quarter: up to 31 quarters, and 2,047 plots in each. Both limits count their hits. A role is looked up from the quarter. When a quarter changes role, every block that keeps the same public buildings keeps all its plots and ids. A block that gains or loses a public building is cut again.

### Landmark

- Every town raises one landmark on high ground that can be seen, and it is placed before any other building.
- Kind follows the tier and the town's resource, style follows the people: a hamlet raises a belfry tower over a well-house, a village a hall with a bell tower, a town a hall with a crenellated tower, a city a keep with a corner turret and spire.
- Its top part is one merged far block, so it reads at distance as a single element. It stands up to 24 m.

### Not yet

- Yards and clutter do not differ by quarter. There are no tannery, smelter, warehouse, boat shed or net rack kinds, and style does not vary by quarter.
- No slum, wealthy quarter, keep quarter or gate suburb.
- The wall is one ring. A road gate gets the `town-gate` structure (`TownGates.cs` `WallGates`) and the wall runs into its piers; a gate too steep, too near a house or out of the wall's reach stays a plain opening, as wide as the road plus a verge measured along the wall (`PlainFlank`), and is counted as `town-gates-plain`. The wall has no towers.
