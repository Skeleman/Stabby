# Settlement resources

Site quality adds one point per nearby resource. The weights are constants in `Towns.cs` (`ObjectField.SiteQuality`):

- mine: an adit mouth within `TownMineM` (2 km), worth `TownMineQ`
- river: a river within `TownRiverM`
- coast: sea within the coast rings
- flat ground: a level ring around the centre
- hub: two or more other landmarks within `TownHubM`

Two more terms pick the reason but add no point, so towns keep their sites:

- farmland: mean fertility (the `fertile` need term) over the centre and flat ring of at least `TownFertileMin`
- defence: the `pass` or `summit` need shape at the centre of at least `TownHoldMin`

Both reuse the POI need terms in `PoiReasons.cs` (`NeedTerm`, `Shape`). Road, water and coast terms are not used here because they need the road net, which needs the town plans. Points for these terms, and ore from the rock field, wait for a slice that re-checks the seeds whose tests need town stairs.

Only the per-tier quality threshold lives in content.

Each `TownPlan` records its main reason in `Resource` (one byte in the ground bake), in this priority order:

| Reason | Site | Role and look |
|---|---|---|
| mine | adit mouth near | mining town: tower landmark, walls, miners |
| coast | sea in the coast rings (harbour) | harbour town: quay, lighthouse, fishers |
| river | river crossing or ford | ferry town: water mill, toll house, farmers |
| pass | saddle between higher ground | fort: tower landmark, walls, guards |
| height | defensible summit | fort: tower landmark, walls, guards |
| farm | fertile soil, or the fallback | mill town: windmill (gin when adobe), farmers |
| crossroads | hub with no other reason | market town: market hall, labourers |

`TownPlan.Defended` (mine, pass, height) is the one rule for walls and the tower landmark. Households take their job from the reason (`HouseholdJob.OfResource`). A mining town also stores its adit in `MineX`/`MineZ`.

Design consequence: a mining town's adit trail tries the town's own gates first, so a trail runs from the town to its mine.

## Works

`TownWorks` (TownWorks.cs) gives each town at most one work, stored in `TownPlan.Works` and placed as a town object in the town's style. The water mill and quay (`water-mill`, `quay` in Works.cs) mark the shared `OverWater` trait, so seat and sea/slope checks skip them.

- Water mill: walk every river segment within reach of the town in 8 m steps, on both banks. The wheel sits 1 m inside the river's half width and the house 3.4 m inland from it, facing the water. Spots are tried nearest the town first. The house must be dry, no more than 1.5 m above the river surface, with its corners on ground it can stand on and its landward corners out of the river, and clear of town members. The wheel dips below the surface.
- Quay: cast 16 rays from the town to the first sea cell, try 7 parallel lines 16 m apart around each hit, and walk each line to the last dry point before the water. The 20 m deck runs from there into the sea: the root stands 0.6 to 3 m above sea level on level land, the ground under the deck stays below deck height, and the tip lies in sea water at least 0.5 m deep. A capsule around the quay must clear town members. The nearest fitting landing wins. Temperate and adobe towns build stone quays; the others build timber decks on piles.
- Dry towns (neither river nor coast): adobe towns get an animal gin (`animal-gin` in Mills.cs: a 4.6 m circular track with kerbs, a central post, millstones and a sweep arm, plus a small mill house in town style), other farm towns get a windmill (`windmill` in Mills.cs: a stone plinth, a tapering plastered tower, a cap and four static cloth sails). Both share one ring search (`TownRiseAt`): 16 directions per ring, off sea, lakes and rivers, off the gate roads, with the pad flat to within the work's foot depth and clear of lanes, gates, members and plots. The windmill takes the highest, most prominent spot 6 to 48 m outside the town edge; the gin takes the spot nearest the plaza, from 10 m past the plaza to 24 m past the edge. Sails do not turn (no GPU animation path for structures yet) and the gin has no animal.
- `WorkUnder` counts the works as town ground, so other features (discoveries, vents, wild objects) stay off them. Ground bakes store the works (format 11).

Towns with no fitting bank or shore, such as cliff coasts, get no work.

Later slices: warehouses on crossroads. Forest edge could become a reason.
