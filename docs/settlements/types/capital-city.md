# Capital city

The one great city of a map: a walled port on a river mouth with a high town above it. It is the other types combined, each as a district.

## Lives on

Everything: sea trade, river trade, roads, rule. It sits where the most resources overlap.

## Terrain needed

| Term | Value | Read from |
|---|---|---|
| Site score | the highest combined score on the map across harbour, river and crossroads terms | per-type scores (card B4) |
| Water | navigable river meeting sea or a great lake, centre within 150 m of both | hydrology, sea distance |
| Low ground | flat to gentle land of at least 500 m by 400 m | slope at the block |
| High ground | a hill or spur at least 20 m above the low town, inside or touching the footprint | height relative to centre |
| Hub | the most settlements within 6 km of any candidate | `TownHubM` |

## How the land shapes the layout

Three guiding lines: the shore, the river and the road up to the hill. The harbour lines the shore; the river divides the low town and is crossed by two or more bridges; the main street runs from the main gate through the great market to the foot of the high town, then climbs. The inner wall rings the high town, the outer wall the low town, and suburbs spill outside the gates. Districts are separated by the river, the walls and the widest streets.

## Districts

| District | Where it sits |
|---|---|
| Keep | Summit of the high ground |
| Temple | High town, below the keep, or an island in the river |
| Wealthy | High town slopes |
| Great market | Low town centre, between harbour and main gate |
| Harbour | Sea front and river mouth |
| Craft | Downstream bank |
| Residential (several) | Low town, both banks |
| Second market | Across the river |
| Slum | Lowest ground against the outer wall, by the harbour's far end |
| Gate suburbs and farm fringe | Outside each gate |

## Landmark

The keep on the hill, seen from everywhere. Second landmarks per district: great temple, lighthouse, the main bridge.

## Style

One family for the city, drawn wider than a town's: each district takes its own subset of options (see `../styles.md`). Keep, temple and walls are carved stone.

## Signature pieces

Double wall with towers and gatehouses, fortified bridge, great temple, guild halls, a long market street, canal or moat, aqueduct or great stair to the high town.

## Ground work

All of it: quays, several bridges, terraces and stairs on the high town, walls stepping over slopes.

## Tiers

Capital only (stage 4). At stage 3 the same plan is built smaller, as a city, without the outer suburbs or second market.

## First sight

A skyline: keep on the hill, temple spire, wall towers, masts, and smoke over a spread of roofs too wide to take in at once.

## Exists today / to build

- Exists: the `city` tier (about 30 buildings in a ring wall) and nothing more. The map already picks its best sites first through `SiteQuality` ordering.
- To build: every piece and district in these pages, then stages 1 to 4 in `../README.md`. This is the last type card.
- Size is bounded by the density budgets, not by this page. If stage 4 cannot pass them, the capital stays at the largest stage that does.

## Open questions

1. Exactly one capital per map, or none on maps with no site good enough?
2. Should the capital always be a port, or may an inland capital on a river and crossroads exist?
3. Is a canal or moat (new water inside the town) worth the hydrology work?
