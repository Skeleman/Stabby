# River mill town

A town that grew where a river falls fast enough to turn wheels: grain, timber and cloth are worked here and sent downstream.

## Lives on

Water power. Grain from the valley, logs floated from upstream.

## Terrain needed

| Term | Value | Read from |
|---|---|---|
| River | within 60 m of the centre, wide enough to be drawn as a river, narrow enough to bridge (under the road bridge span limit) | hydrology; `roads.bridge` in `content/objects.json` |
| River fall | a visible drop through the site: at least 2 m over 150 m | water surface along the reach |
| Slope class of the core | flat to gentle on at least one bank | slope at the block |
| Relief on a 150 m ring | under 20 m | as `TownFlatM` measures, looser |

## How the land shapes the layout

The river is the spine. One street runs along each bank; the main street crosses the river at the bridge and the market sits at the bridge head on the flatter bank. A mill race leaves the river above the fall and rejoins below it; mills stand along the race, not on the river itself. The town is long and thin, wider on the flat bank.

## Districts

| District | Where it sits |
|---|---|
| Market | Bridge head on the flatter bank |
| Craft (mills) | Along the race, at and below the fall |
| Residential | Upstream of the mills on both banks |
| Farm fringe | Flat ground away from the river |
| Temple or keep (large town up) | The rise above the bridge |

## Landmark

The great mill: the largest building in town, with the biggest wheel, at the fall. Larger tiers may have a fortified bridge instead.

## Style

Timber and plank by default (stone ground floors near the water). Carved stone in uplands. Leans to gable and half-hip roofs, plank walls on mills.

## Signature pieces

Water wheel, mill race and sluice, weir, timber yard with log stacks, drying racks, a bridge with a mill beside it.

## Ground work

Bridge (required), quay strip on the mill bank, a short retaining wall along the race. The race itself is a narrow carve following a contour.

## Tiers

Village to large town. A village has one mill and a ford or footbridge.

## First sight

A turning wheel and white water at a weir, roofs lined along both banks, one bridge.

## Exists today / to build

- Exists: river proximity in `SiteQuality`; `Orient` already aligns the main lane to the nearest river; road bridges over wide rivers.
- To build: river fall as a site score, mill and wheel objects (an animated part), the race, in-town bridges on narrower water.

## Open questions

1. Should the wheel turn (an animated object part), or is a static wheel enough at first?
2. Is a carved mill race worth its ground work, or should mills stand directly on the bank?
