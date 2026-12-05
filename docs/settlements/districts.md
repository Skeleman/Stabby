# Town districts

Roadmap row 34, slice 1. Code: `Towns.cs` (`TownDistricts`, `DistrictAt`, `SiteRoles`), data: `TownDistrict` in `ObjectDefs.cs` and the `districts` blocks in `content/objects.json`.

## District per member and plot

`TownPlan.MemberDistricts` and `TownPlan.PlotDistricts` give an index into the town's `Districts` list. Each one comes from where the thing stands:

- Within the market reach of the centre: market. The reach is `PlazaM + LaneWidthM/2 + SetbackM + YardM`. All lanes start at the centre, so the centre is the main crossroads.
- Outside `TownRadius`: farm, when the town has a farm district.
- Anywhere else: residential.
- If the preferred district does not fit the member's site place (`TownDistrict.Fits`), the first district that does fit is used. So a house on a lane is always residential, and a well, inn or stall is always market.
- Fences belong to the farm district. Walls belong to no district (-1).
- A plot takes the district of the house it pads.

## Civic buildings by land

`SiteRoles` runs after `StyleTown`. It keeps each town's set of town-building roles and each building's style, and only moves roles between the slots already laid out. It has no RNG. Roles take sites in this order:

1. Shrine (keep/temple): the highest ground.
2. Market, then townhouse: nearest the crossroads.
3. Smithy, then workshop (smelly trades): the outskirts and low ground, with a bonus within `WaterM` of a river or lake. Low ground near water stands in for downstream.
4. Granary: farthest from the centre, on the fringe toward the fields.

## Not yet

- Harbour: no district role or building kind in the data yet. When one is added, its rule is the coast or river edge, from `TownWater` and `w.Sea`.
- Districts do not move slots or choose lanes yet. They only label places and pick kinds within the slots that `LayTown` already made.
