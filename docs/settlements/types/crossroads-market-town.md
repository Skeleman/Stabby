# Crossroads market town

A town that exists because roads meet. The market square is the town; everything else grew round it.

## Lives on

Trade and travellers: markets, inns, stabling, tolls.

## Terrain needed

| Term | Value | Read from |
|---|---|---|
| Crossing | three or more road arms meeting within 100 m | `Roads.cs` |
| Hub | at least two other settlements within 6 km | `TownHubM` in `Towns.cs` |
| Slope class of the core | flat to gentle over at least 200 m | relief on a 150 m ring under 12 m (`TownFlatM`) |
| Water | none needed nearby; wells serve | |

## How the land shapes the layout

The roads are the guiding lines. They do not cross at a point: they enter a large market square from its corners and sides. Each road is a spine lined with inns and shops; blocks fill the wedges between roads, densest at the square and thinning outward. The outline is a star whose points reach along the roads. With open flat land, this is the most regular plan of any type.

## Districts

| District | Where it sits |
|---|---|
| Market | The square and the first block around it |
| Gate suburb | Along each road outside the wall: inns, stables, carters' yards |
| Craft | One wedge, behind the square |
| Residential | The other wedges |
| Wealthy (city up) | Fronting the square |
| Temple or keep | On the square or the nearest rise |
| Farm fringe | All round |

## Landmark

A market hall or cross in the square, with a clock or bell tower above it visible down every road.

## Style

Follows the biome. Leans to the family's richest shop fronts on the square: arcaded ground floors, jetties or balconies, painted signs.

## Signature pieces

Covered market hall, market cross, arcades round the square, coaching inns with yard arches, signposts, toll gate, wagon park, horse troughs.

## Ground work

A large levelled square; little else.

## Tiers

Village (an inn at a fork) to city.

## First sight

Roads converging on a tower, a wide open square full of awnings, inns at every entrance.

## Exists today / to build

- Exists: hub quality point; tee, fork and cross lane layouts; market square ring with stalls; `inn` and `lone-inn`; road network between towns.
- To build: placing the town on an actual road junction, the square as the centre with roads entering it, market hall, arcades.
- Ordering problem to solve when carding: roads are routed between towns, so the junction does not exist before the town does. The practical rule is to site this type by hub count, then make the roads from its neighbours arrive as separate arms.

## Open questions

1. Should every large crossroads on the map get at least an inn or hamlet?
2. How big may the square be: a 30 m market, or a 60 m fairground?
