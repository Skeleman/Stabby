# Style families

A style is a family plus a set of options. Families are mostly incompatible: a town is built in one. Options swap freely inside a family, so two towns of the same family still differ, and two houses in the same street still differ.

## Where this stands

| Item | State |
|---|---|
| Structure kit primitives (box, column, band, round, tube, dome) | exists, `StructureKit.cs` |
| House parts (plinth, timber frame cell, panel, window, jetty, annex, pitched roof, gables, chimney, porch, steps) | exist as functions in `Buildings.cs`, not as data |
| House variety | 16 fixed variants of `house`: cottage, longhouse, jettied upper storey, lean-to annex, with thatch or plank gables and hip roofs |
| Styles as data | only for dungeons: `styles` in `content/objects.json` holds `crypt` (stone and trim material) |
| Kit materials | timber, plank, plaster, thatch, iron, cloth, turf families in `content/materials.json` |
| `b/building-styles` (ROADMAP, in progress) | regional styles per biome (stone, adobe flat roof, stilts, timber) and building roles (inn, smithy, granary, shrine, workshop) from the shared kit |

This page continues `b/building-styles`: that branch brings the first regional looks and roles; cards A3 and A4 in `README.md` turn them into families with option slots as data. If the branch lands something that disagrees with a table here, the branch wins and this page is corrected.

## Slots

Every family fills the same slots. A slot is a list of options in kit data; an option is a kit part with parameters, never a special case in a building.

| Slot | Decides |
|---|---|
| Plan | Footprint and storeys: the layout of rooms and wings |
| Wall | Wall build-up and infill |
| Door | Door leaf and surround |
| Window | Opening shape and shutter |
| Pillar | Posts, columns and porch supports |
| Arch | How openings and passages are spanned |
| Roof form | Shape of the roof |
| Roofing | Covering and its laying pattern |
| Trim | Bands, eaves, ridge, corner and gable ornament |

## The draws

| Draw | Stream | Picks |
|---|---|---|
| Town | one stream per town for style | Family (biased by biome and resource), then a subset of 2-3 options per slot, one accent material and one trim colour. This subset is the town's look |
| District | one stream per district | May narrow the subset further (slum: cheapest wall and roofing; temple or keep: richest trim) |
| Building | one stream per building | One option per slot from the town subset |

Rules:

1. **Per-building seeded pick.** Each building draws its own combination; nothing is picked by position or index in a row.
2. **Neighbours do not repeat.** A building may not match the full combination of any neighbour sharing its street frontage within two plots, and may not share both plan and roof form with the building directly next to it. On a clash it redraws from its own stream, up to a fixed number of tries, then varies trim only.
3. **Options are kit data.** A new door is a new entry in the family's door list. No building, type or town has its own branch in code.
4. **Roles keep their silhouette.** An inn, mill or smithy fixes its plan options; the remaining slots still draw from the town subset, so the inn belongs to its town.
5. **Subset size sets character.** A subset of 2-3 options per slot across nine slots still gives hundreds of combinations, while keeping a town visibly coherent. The capital draws wider subsets per district instead of one for the whole city.
6. **Checked.** `CheckTowns` gains a neighbour-repeat count that must be zero.

## Timber and plank

Today's houses. Forested and wet lands; anywhere wood is the cheap material.

| | |
|---|---|
| Materials | hewn and sawn timber, lime plaster, thatch, plank; fieldstone plinth. All exist |
| Biomes | temperate forest, temperate rain, boreal; wetland and mangrove with the stilt plan |
| Resources | forest, river, fishing |
| Kit reused | timber frame cell, panel, jetty, annex, pitched roof, porch, fences, `road-bridge` timber |

| Slot | Options |
|---|---|
| Plan | cottage; longhouse; jettied two-storey; L-plan with annex; stilt house on posts |
| Wall | plaster panel in frame; close studding; horizontal plank; log course; plank over stone ground floor |
| Door | plank ledged door; split stable door; double barn door; door under jetty with side posts |
| Window | square shuttered; mullioned pair; small high slot; oriel under jetty |
| Pillar | square hewn post; braced post; turned porch post; stone-footed post |
| Arch | flat lintel; braced lintel; shallow timber arch |
| Roof form | gable; hip; half-hip; catslide over annex; steep A-frame |
| Roofing | thatch with butt courses; plank shingle; turf; split shake |
| Trim | bargeboards; ridge crest; painted band; carved corner post; hanging sign bracket |

## Adobe

Dry lands where timber is scarce and earth is free. A light-fantasy earth style: soft, swollen plaster masses with heavily rounded edges, timber used sparingly as outriggers, brackets and galleries. Morrowind's Hlaalu towns are a mood reference only; no shapes are copied.

| | |
|---|---|
| Materials | `adobe` and `plaster` (restyled to adobe), `timber`, `plank`, `iron` panes, `stone` thresholds |
| Biomes | desert, shrubland, savanna, cold desert |
| Resources | oasis or river in dry land, caravan road, salt |
| Kit reused | `Box` with the shared arris radius, battered slabs (batter + taper), `Round` discs and domes, `DoorLeaf` shared with timber houses, `Railing`, `Steps` |

| Slot | Options |
|---|---|
| Plan | single cell; two-storey with front gallery; cell with annex |
| Wall | battered earth slabs that thin upward, rounded edges; fat rounded corner piers that rise past the roof and hide every timber end |
| Door | short plank leaf under a stepped rounded head, stone threshold |
| Window | round porthole with timber cross and sill; arched window; small upper oculi on two storeys |
| Pillar | rounded corner pier; curved buttress fins on side and back walls |
| Roof form | flat deck behind the soft wall tops; rounded roof room or plaster dome with a porch; tapered round chimney |
| Roofing | packed earth |
| Trim | swept plank canopy over the door on timber outriggers with curved brackets; wooden gallery with railing on two storeys; lantern bracket |

Rules: timber never pokes past a rounded plaster corner, and there are no beam ends or water spouts.

## Carved stone

Rock-rich land: quarries, mountains, old capitals. Heavy, permanent, expensive. The family of keeps, temples and walls even in towns of another family.

| | |
|---|---|
| Materials | dressed stone (to add), `fieldstone-grey`, `pale-stone`, `columnar-basalt`; slate or stone tile (to add) |
| Biomes | alpine edges, steppe, temperate forest uplands, any cliff or quarry site |
| Resources | quarry, mine, capital wealth |
| Kit reused | masonry, vault, portal and stair from the dungeon kit in `Dungeon.cs`; `town-wall`, `watchtower`, `monument` |

| Slot | Options |
|---|---|
| Plan | block house; tower house; hall with undercroft; row house on a terrace; rock-cut front on a cliff face |
| Wall | coursed rubble; ashlar; rusticated ground floor; ashlar with string courses |
| Door | round-arched door; lintel with relieving arch; recessed porch; double door with carved surround |
| Window | round-headed single; paired with centre column; narrow loop; square with stone mullion |
| Pillar | round column with plain cap; square pier; clustered shaft; rock-cut pilaster |
| Arch | round; pointed; segmental; corbelled |
| Roof form | steep gable; hip; stepped gable; flat with battlement |
| Roofing | stone slab; slate in straight courses; slate in diminishing courses; lead-grey sheet on vaults |
| Trim | string course; corbel table; carved keystone; corner quoins; finials |

## Exoskeleton and bone

Lands with no timber and no easy stone, where great creatures leave shells and bones: tundra coast, salt flats, deep desert. Built from found forms, not cut ones; curved ribs and plates set the shapes.

| | |
|---|---|
| Materials | `aged-bone` (exists), chitin plate and hide (to add), `salt-crust` and turf for packing |
| Biomes | tundra, cold desert, desert, salt flats |
| Resources | hunting grounds, a giant carcass, whaling coast |
| Kit reused | tube and dome primitives, the `bones` giant bones object, cloth, turf roof |

| Slot | Options |
|---|---|
| Plan | rib longhouse; carapace dome; cluster of small domes; half-buried pit house; skull hall |
| Wall | hide stretched on ribs; stacked plate; turf-packed bone; salt block base |
| Door | jaw arch; hide flap; plate door on thongs; tunnel entrance |
| Window | smoke hole; gap between ribs; thin scraped-hide pane |
| Pillar | long bone post; lashed bone bundle; tusk pair; vertebra stack |
| Arch | paired ribs; jaw; single tusk span |
| Roof form | rib vault; carapace dome; hide tent; turf mound |
| Roofing | overlapping plate; lashed hide; turf; scale courses |
| Trim | horn finials; tooth rows; dyed cord lashings; hanging charms; skull over the door |

## Why families do not mix

| Pair | Why it fails |
|---|---|
| Timber with adobe | Pitched wet-climate roofs against flat dry-climate ones; the rooflines contradict the weather |
| Timber with bone | Both are frames, but straight sawn members against curved found ones never share a joint |
| Adobe with carved stone | Soft rounded mass against sharp coursed mass; trim scales differ |
| Bone with anything | Its shapes come from the animal, not from a builder's grid |

Allowed crossings, as one rule: **landmark and defence plots may use carved stone in any town**, because keeps, temples and walls are built to outlast the houses. Everything else stays in the town's family.

## A fifth and sixth family

Not proposed yet. Stilt building is a plan option of timber, not a family. Reed and woven building (wetland, mangrove) is the best candidate if wetland towns need more than stilts.

## Open questions

1. Should the bone family be common in its biomes, or a rare sight on a few maps?
2. Is carved stone for landmarks and walls in every town acceptable, or should adobe and bone towns have landmarks in their own family only?
3. How visible should the town subset be: clearly one look per town, or only a lean?
