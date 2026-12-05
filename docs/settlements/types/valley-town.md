# Valley town

A farming town on a valley floor, strung along the road that follows the valley. The plain, common type that the others stand out against.

## Lives on

Farmland: grain, orchards, stock.

## Terrain needed

| Term | Value | Read from |
|---|---|---|
| Valley floor | flat to gentle ground at least 150 m wide | slope at the block |
| Valley sides | ground rising at least 30 m within 600 m on two opposite sides | height along two rays across the valley |
| Water | a stream or river within 250 m | `TownRiverM` in `Towns.cs` |
| Flood margin | core at least 2 m above the river surface | water surface from hydrology |

## How the land shapes the layout

The valley axis is the guiding line. One long main street follows it on the first dry rise above the stream, widening in the middle into a market street or green. Short cross lanes run to the stream on one side and to the fields on the other. Farmsteads thin out along the road at both ends. The town is several times longer than it is wide.

## Districts

| District | Where it sits |
|---|---|
| Market | The widened middle of the main street |
| Residential | Both sides of the main street |
| Craft | Toward the stream |
| Farm fringe | Across the floor and at both ends; the largest fringe of any type |
| Temple or keep (large town up) | A knoll at the valley side |

## Landmark

A temple or shrine hall on a knoll beside the town, or a great tithe barn at the market. Modest by design.

## Style

Follows the biome: timber and plank in forest, adobe in dry valleys, carved stone in uplands. Leans to low wide plans (longhouse, courtyard) and the family's plainest trim.

## Signature pieces

Tithe barn, granary, orchard rows, hay stacks, field walls and hedges, a ford or footbridge, a village green with a great tree.

## Ground work

Almost none: level pads under buildings, one small bridge or ford. This is why it is the first type to build.

## Tiers

Hamlet to large town.

## First sight

A long ribbon of roofs on a green floor between two slopes, fields in strips either side.

## Exists today / to build

- Exists: this is close to what `Towns.cs` builds now: a main lane along a river or contour, houses both sides, paddocks from `FieldsMin` and `FieldsMax`, flat-site and river quality points.
- To build: valley detection (sides rising both ways), the long thin proportion, a real farm fringe with crops, barn and granary roles.

## Open questions

1. Are crop fields a ground coat, placed objects, or both?
2. Should the valley town be the default when no other type scores well?
