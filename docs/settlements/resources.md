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

Later slices: mills on river towns, quays on coast towns, warehouses on crossroads. Forest edge and fertile soil could become resources.
