# Mountainside town

A terraced town climbing a slope: streets wind upslope along the contours, and every row of houses looks over the roofs of the row below.

## Lives on

A pass road, high pasture, terraced crops, or a shrine people climb to.

## Terrain needed

| Term | Value | Read from |
|---|---|---|
| Slope class of the core | moderate to steep (10-70%) across the footprint, fairly even | slope at the block |
| Rise | at least 40 m from the lowest to the highest street | height across the footprint |
| Aspect | one dominant downhill direction (not a ridge top or a bowl) | gradient direction agreement |
| Rock | no cliff band wider than 30 m crossing the footprint | slope classes |
| Foot | a road or valley floor at the bottom | road or valley nearby |

## How the land shapes the layout

Contours are the guiding lines. The main street is a switchback road climbing from the foot to the top, kept under moderate grade; contour streets branch from each bend. Each contour street has one row of houses on its uphill side, standing on a terrace, and a retaining wall with a parapet on its downhill side. Stairs cut straight up the fall line between street levels, crossing the switchbacks. The town is widest at the bottom and narrows to its landmark.

## Districts

| District | Where it sits |
|---|---|
| Market | The widest terrace, at the lowest or second switchback |
| Residential | The contour streets |
| Wealthy (city up) | Upper terraces |
| Temple or keep | The top |
| Craft | The foot, by the road |
| Farm fringe | Crop terraces beside and below the town |

## Landmark

A temple, monastery or keep at the top of the long stair, with the stair itself as the approach.

## Style

Carved stone in cold mountains; adobe on dry mountainsides; timber with stone ground floors in wet forested ones. Leans to plans with a lower storey entered from the street below, and deep eaves.

## Signature pieces

The long stair, terrace walls with drain spouts, crop terraces, houses bridging over a stair, prayer or boundary posts on the switchbacks, a water channel running down beside the stair.

## Ground work

Terraces and retaining walls (required), stair cuts (required), switchback street cut along contours, small bridges over gullies.

## Tiers

Village to city.

## First sight

Stacked bands of roofs and walls up a slope, a zigzag road and one straight stair, something large on top.

## Exists today / to build

- Exists: streets follow the contour (`TownStreets.cs`); trails already switch to stair segments by grade; a natural terrace relief family in `Relief.cs` gives stepped hills that suit this type.
- To build: slope-class siting, terraces, in-town stairs, switchback streets. Today such ground is rejected outright (`reliefM` 30-36 and house `slopeMax` 0.1).

## Open questions

1. How tall may a single retaining wall be before the town must add another terrace?
2. Should crop terraces count as part of the town footprint for clearing and budgets?
