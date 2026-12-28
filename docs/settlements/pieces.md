# Town pieces

The templates a town is assembled from. Each is a blueprint: parameters as data in `content/objects.json`, one stream per piece, one rule per purpose. No piece has a per-type exception; a type changes parameters, never the rule.

Slope classes are defined in `README.md`.

## Shared systems first

Town ground work must not become a town-only path. Each piece builds on a system that roads, trails and wild sites also use.

| System | State | Used by |
|---|---|---|
| Ground edit: level, terrace, cut | **To build** (card A1). `FeatureEdit` in `Features.cs` has add and carve shapes for natural features, queried through `EditGrid`; no shape levels ground to a height | plots, streets, terraces, quays; later road cuttings and site yards |
| Stair rule | Exists for trails: a `RoadSegment.Stairs` segment where grade is between `TrailGrade` and `StairGrade`, never wet (`Roads.cs`) | town stairs |
| Road and lane segments | Exist: `RoadSegment` kinds dirt, ford, lane, tunnel, bridge, stairs | streets |
| Bridge rule | Exists for roads over wide rivers: `roads.bridge` in `content/objects.json`, `RoadBridges.cs` | in-town bridges |
| Wall run | Exists: `Structures.cs` wall span, overlap, cope; `town-wall`, `dry-stone-wall`, `wall-head` | town wall, retaining wall, quay face |
| Contact rules | Exist: buried skirts, contact stamps, contact darkening on every ground part (rule 11) | every piece |

## Piece table

| Piece | Purpose | Builds on |
|---|---|---|
| District | A named area with one role | `districts.md`, town plan |
| Block | Land enclosed by streets, divided into plots | streets |
| Plot | One building's land with a street frontage | ground edit |
| Street | Movement; sets the grain of the town | lane segments |
| Square | Open space where streets meet | ground edit, lane segments |
| Landmark plot | The one place the town is known for | plot, ground edit |
| Wall and gate | Edge and entry. The gate exists: `TownGate.cs`, `town-gate`, 10 variants in 5 styles | wall run |
| Retaining wall and terrace | Flat land on a slope | ground edit, wall run |
| Stair and walkway cut | Foot routes across levels | stair rule, ground edit |
| Bridge | Streets over water or a gap | bridge rule |
| Quay | A built edge to water | ground edit, wall run |

## District

| | |
|---|---|
| Parameters | role, share of town area, min and max blocks, siting terms (see `districts.md`), style narrowing, building role weights |
| Terrain | Claims blocks by score; a district with no valid ground is dropped and its share goes to residential |
| Today | Quarters between the streets, each with one role (`districts.md`, Implemented) |

## Block and plot

| | |
|---|---|
| Parameters | block depth 20-40 m, plot frontage 5-12 m, plot depth 10-25 m, setback, yard share, shared-wall chance |
| Terrain | Flat and gentle: plots take ground as it is with a level pad per building. Moderate: plots step, each on its own pad. Steep: only with a terrace (below). Cliff and water: never |
| Rule | Every plot fronts a street. Buildings face their frontage. Corner plots take the larger building |
| Variety | Each plot draws its building options (plan, door, window, roof and the rest) from the town kit by the rules in `styles.md`; neighbours never share a combination. Options are kit data, so a plot has no special cases |
| Today | `TownPlots.cs` cuts each block into plots that front a street; `SeatPlots` levels a pad per building within the pad cap |

## Street

| | |
|---|---|
| Parameters | class (spine, cross, alley), width (alley 2.5 m, cross 4 m, spine 6-8 m), max grade, surface material, light spacing |
| Rule | The spine follows the town's guiding line: river bank, shore, valley floor, contour or incoming road. Cross streets leave it at intervals set by block depth. A street may not exceed moderate grade; where it would, it turns along the contour or becomes a stair |
| Terrain | Flat: near-straight with slight bends. Moderate: follows contours, switchbacks upslope. Steep: only as stairs or walkways |
| Today | `TownStreets.cs` lays main, cross, lane and waterside streets with a grade cap per class; steeper cross streets and lanes become steps |

## Square

| | |
|---|---|
| Parameters | role (market, landing, forecourt, well), size 10-60 m across, levelled or stepped, centre object |
| Rule | A square sits where two or more streets of spine or cross class meet. It is levelled as one pad; on moderate ground it is cut into the hill with a retaining wall on the high side |
| Today | Towns and cities get one round square (`streets.square` in `content/objects.json`): a disc road segment, levelled as a road bed, with the well in its middle and streets ending at its border. The square is left out where the ground falls more than a road bed may cut |

## Landmark plot

| | |
|---|---|
| Parameters | landmark object, siting term (highest ground, water edge, spine end, centre), clear radius, forecourt size, sight-line streets |
| Rule | One per town, placed before blocks are divided. At least one street runs straight at it for its last 30 m. Nothing taller stands within its clear radius |
| Today | `town-landmark` in each town's civic district, sited by `SiteLandmark` before the other sites (see `districts.md`, Landmark). Not yet: forecourt, a street aimed at it, the nothing-taller rule |

## Wall and gate

| | |
|---|---|
| Parameters | wall object, height, tower spacing 40-70 m, gate count, gatehouse object, which districts lie inside |
| Rule | The wall follows the outline of the districts it encloses, offset outward, simplified to long runs. It prefers the crest of rises and the bank of water. A gate stands wherever a spine or incoming road crosses the line. Water and cliff replace wall where they already defend |
| Terrain | `town-wall` stands upright; `WallTops` picks one straight top line per run, up to grade 0.8 in steps of 0.1, and buries the foot |
| Today | `RingWall` builds a circle with one gate gap on the main axis; `Snug` clips lanes to it. No gatehouse or tower object |

## Retaining wall and terrace

| | |
|---|---|
| Parameters | terrace depth 8-20 m, wall height 1.5-5 m, wall material from the town style, batter, drain spouts, parapet |
| Rule | A terrace is a level strip along a contour, cut on the uphill side and filled on the downhill side, with a wall on the fill face. Wall height never exceeds its limit; if the slope needs more, add another terrace. The wall is a wall run and gets the same skirts and contact stamps as any wall |
| Terrain | Moderate: one or two low terraces. Steep: stacked terraces, each one plot deep. Cliff: none |
| Today | On a hillside house rows leave room for one or two rows of plots and their wall between lanes. House rows, fields and garden banks stand on levelled plots that share walls, cuts and stairs (`docs/ground-pads.md`); walls stay within the 1.5 m pad cap |

## Stair and walkway cut

| | |
|---|---|
| Parameters | width 1.5-3 m, landing every 3 m of rise, rail, surface material |
| Rule | Where two streets at different levels are closer in plan than a street could link them, join them with a stair that uses the trail stair grades. A walkway is a narrow level cut along a steep face with a parapet. Both are cut into the ground by the ground edit so they sit in the slope |
| Today | Stair segments exist on trails only. Dungeon stairs (0.25 m rise, 0.45 m tread) show the kit proportions to reuse |

## Bridge

| | |
|---|---|
| Parameters | span limit, deck width by street class, clearance, bridge object from the town style, buildings on bridge (yes or no) |
| Rule | A street crosses water or a gap by a bridge when the span is under the limit; otherwise the street ends at a landing. One rule with the road bridge: same crossing test, same crowding limit, shorter spacing inside a town |
| Today | `road-bridge` in hewn timber with four variants; placed only where a road crosses a wide river, at least 150 m apart per river. No stone bridge |

## Quay

| | |
|---|---|
| Parameters | quay height above water 1-2 m, apron depth 6-15 m, pier count, pier length 10-40 m, mooring posts, steps to water |
| Rule | A quay is a terrace whose low side is water: a level strip along the bank with a wall face to the water. Piers run out square from it where depth allows. Sea, lake and river quays are the same piece with different heights |
| Terrain | Needs a bank that is flat to moderate for the apron and water deep enough within pier reach |
| Today | Missing. No quay, pier or boat object |

## Open questions

1. Should the ground edit be allowed to move as much earth as a real terrace needs (several metres), or stay shallow and let buildings step?
2. Are buildings on bridges wanted for the larger tiers?
3. May a town wall be left open on a side that water or cliff already closes?
