# Mining town

A rough working town below a mine: ore comes down a track, is crushed and smelted by a stream, and leaves by road.

## Lives on

Ore from a mine adit.

## Terrain needed

| Term | Value | Read from |
|---|---|---|
| Mine | an adit within 150-600 m, linked by a trail | `Mines.cs`; mine trails in `Roads.cs` |
| Height | town lies below the adit | height difference |
| Slope class of the core | gentle to moderate; a bench or valley head | slope at the block |
| Water | a stream within 200 m for washing and smelting | hydrology |
| Road | reachable by a cart road (moderate grade) | `Roads.cs` |

## How the land shapes the layout

The ore track from the adit to the works is the spine. The works sit where the track meets the stream; the town grows along the track above and the road out below. Streets are short and irregular, following the track rather than a plan. Spoil heaps fan out below the adit and beside the works. Nothing is grand except the works.

## Districts

| District | Where it sits |
|---|---|
| Craft (works) | Where track meets stream: crusher, smelter, smithy |
| Market | On the road just below the works; small |
| Residential | Along the track, rows of small houses |
| Slum (large town up) | Beside the spoil heaps |
| Farm fringe | Little or none |

## Landmark

The smelter chimney with its smoke, or the headframe over the shaft if the mine has one.

## Style

Timber and plank in forest; carved stone (rough coursed rubble) in bare mountains. Leans to the cheapest wall and roofing options, plank lean-tos, few windows.

## Signature pieces

Mine rail and carts running into town, ore chute, crusher wheel, smelter with chimney, spoil heaps, slag, timber stacks for pit props, charcoal mounds.

## Ground work

Level pads for the works, a retaining wall under the ore track, spoil heaps as added ground, a small bridge over the stream. Terraces if the bench is narrow.

## Tiers

Hamlet (a miners' camp) to large town.

## First sight

A plume of smoke, a rail line coming down a scarred slope, grey heaps, tight rows of plain roofs.

## Exists today / to build

- Exists: mines with timbered adits and a shaft (`Mines.cs`, `MineKit.cs`), `mine-timber`, `mine-rail`, `mine-cart` objects, trails from landmarks to most mine mouths, `CheckMines`.
- To build: mine distance as a site score; a town placed because of a mine rather than a mine linked afterward; works buildings; spoil heaps; smoke. Mines are few per map today, so this type is rare until there are more.
- To confirm when carding: mines are placed with the feature edits and towns are planned in the object stage, so a town reading mine positions should be possible, but the order needs checking in code.

## Open questions

1. Should each map guarantee one mining town when a mine has a valid site, or leave it to scores?
2. Is surface rail from adit to works wanted, given rails exist only underground today?
