# Settlement resources

Site quality adds one point per nearby resource. The weights are constants in `Towns.cs` (`ObjectField.SiteQuality`):

- mine: an adit mouth within `TownMineM` (2 km), worth `TownMineQ`
- river: a river within `TownRiverM`
- coast: sea within the coast rings
- flat ground: a level ring around the centre
- hub: two or more other landmarks within `TownHubM`

Only the per-tier quality threshold lives in content.

Each `TownPlan` records its dominant resource in `Resource`, one of farm, mine, coast, river or crossroads, in that priority order: mine, coast, river, crossroads (hub), then farm as the fallback. A mining town also stores its adit in `MineX`/`MineZ`.

Design consequence: a mining town's adit trail tries the town's own gates first, so a trail runs from the town to its mine.

## Works

`TownWorks` (TownWorks.cs) gives each river or coast town one work, stored in `TownPlan.Works` and placed as a town object in the town's style. Both are Structures kit shapes (`water-mill`, `quay` in Works.cs) and mark the shared `OverWater` trait, so seat and sea/slope checks skip them.

- Water mill: walk every river segment within reach of the town in 8 m steps, on both banks. The wheel sits 1 m inside the river's half width and the house 3.4 m inland from it, facing the water. Spots are tried nearest the town first. The house must be dry, no more than 1.5 m above the river surface, with its corners on ground it can stand on and its landward corners out of the river, and clear of town members. The wheel dips below the surface.
- Quay: cast 16 rays from the town to the first sea cell, try 7 parallel lines 16 m apart around each hit, and walk each line to the last dry point before the water. The 20 m deck runs from there into the sea: the root stands 0.6 to 3 m above sea level on level land, the ground under the deck stays below deck height, and the tip lies in sea water at least 0.5 m deep. A capsule around the quay must clear town members. The nearest fitting landing wins. Temperate and adobe towns build stone quays; the others build timber decks on piles.
- `WorkUnder` counts the works as town ground, so other features (discoveries, vents, wild objects) stay off them. Ground bakes store the works (format 11).

Towns with no fitting bank or shore, such as cliff coasts, get no work.

Later slices: warehouses on crossroads. Forest edge and fertile soil could become resources.
