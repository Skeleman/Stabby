# World design

The world Stabby is building toward. Lane briefs point here the way they
point at `docs/settlements`. Status words: done (on main), now (a lane is
open), next, later, idea (intent, open to change).

## Vision

A huge, believable landscape grown from authored rules: long views, unique
places to stumble on, very large towns, and creatures built from reusable
parts. Reuse is what makes the scale affordable.

| Pillar | In practice | State |
|---|---|---|
| Believable land | Relief, water, climate, life and people follow one causal chain; nothing is placed at random | done for land, partly done for people |
| Far views | Every detail threshold is a screen size; mountains, forests and towns read from kilometres away | done, tuning |
| Discovery | Rare landmarks, caves, ruins and odd features; not every seed has every feature | done, growing |
| Big settlements | District towns up to one Novigrad-scale capital, each with a landmark and style | next (streets, blocks and plots at every size; no capital yet) |
| Living world | NPCs, animals and creatures share one behaviour system; NPCs own things and have households | animals done, NPCs later |
| Exploration first | Punchy's gameplay: exploration and character interaction; combat waits | combat deferred |
| Look | Stylised natural realism, real palettes, organic noise, foliage not cartoony, truly dark nights and caves | done, ongoing |

## Pipeline

Each stage reads only what came before it (see CLAUDE.md rule 2).

| Stage | Decides | State |
|---|---|---|
| Sketch | Continents, mountain spines, coasts | done |
| Terrain + drainage | Heightfield, erosion, rivers, lakes, canyons, mesas | done; climate-shaped erosion now |
| Climate | Temperature from latitude and altitude, rain from wind and rain shadow | done |
| Biomes | 13 biomes plus sub-variants from climate, altitude and water | done |
| Features | Trees, rocks, ground cover, special features | done, growing |
| Caves | Sparse carve edits after hydrology, so caves respect rivers | done |
| Placement | Sites scored by water, flatness and neighbours | done; resources not yet a factor |
| Roads and towns | Road network with fords, bridges, tunnels and stair trails; towns grow along it | done, scaling up |

Detail picks its level from screen size, not distance. Every random choice
comes from a named stream, and output changes bump the generator version.

## Biomes

Biomes are data in `content/biomes.json`: climate bounds, palette, plant
sets, and sub-variants for variety inside one biome.

| Biome | Rule | Sub-variants |
|---|---|---|
| Tundra | -25 to 2 °C | |
| Boreal | cold, wet | spruce taiga, fir stand, bog opening |
| Steppe | 250-650 mm rain | |
| Temperate forest | mild, wet | oak wood, beech stand, meadow glade, conifer stand |
| Temperate rainforest | 2000-5000 mm rain | |
| Shrubland | mild, dry | |
| Desert | hot, very dry | dune sea, gravel plain, rocky plateau |
| Savanna | hot, seasonal | wooded parkland, open grassland |
| Tropical forest | hot, wet | |
| Cold desert | cold, very dry | |
| Alpine | above 600 m | heath, scree field |
| Wetland | below 250 m, water within 90 m | |
| Mangrove | below 8 m, coast within 135 m | |

Sub-variants also read the bake-time geology (`GeoFields`): fertility and
soil depth against the biome's own mean, floodplain nearness, and rock kind.
Oak and fir take rich soil, beech and fir take limestone, conifers take
granite and sandstone, meadows and bogs take floodplains. Geology only picks
among variants with the climate pick's relief kind (`Relief.KindOf`), so
terrain, rivers and caves never move; desert, savanna and alpine variants
each have their own relief and stay climate-only. Nothing extra is stored;
only the zone byte changes.

All are done. Biomes blend over a band rather than a hard line (now). More
sub-variants per biome so a long walk keeps changing (next). Real plant
palettes first; fantasy flora appears as rare special features, not whole
biomes.

## Settlements

Details live in `docs/settlements`. Towns look built by people who lived on
that land: terrain-fitted, split into districts, each with its own style and
a landmark seen from afar.

Hierarchy: town type, town, district, block, plot, building, kit piece. Each
level expands from its own stream.

| Stage | Footprint | Buildings | Districts | State |
|---|---|---|---|---|
| 0 | 200 m | 30 | 1 | done |
| 1 fitted town | 250-300 m | 40-60 | 2-3 | done |
| 2 large town | 350-450 m | 100-150 | 4-5 | next |
| 3 small city | 550-650 m | 250-400 | 6-7 | later |
| 4 capital | 800-1000 m | 600-1000 | 8-10 | later |

Each stage ships only inside the density budget.

- Town types (next): capital, cliffside, crossroads market, harbour, mining
  town, mountainside, river mill, valley town. The type sets the layout
  skeleton and landmark.
- Styles (now): every building fills the same slots (plan, wall, door,
  window, pillar, arch, roof form, roofing, trim). A town draws a style
  family from biome and resources, then a small option subset per slot.
  Districts narrow it, from cheapest slums to richest temple quarter.
  Families: timber and plank, stone, adobe, stilts.
- Layout (next): clear path hierarchy with squares at nodes; edges from
  walls, rivers, cliffs and shores; districts readable by architecture,
  palette and light; landmarks framing streets; messy trades at the edges
  or by water. Doors and alleys 1.5-2x real width for camera and NPCs.
- Scale: one capital per world. Each race has one primary small city with a
  mixed population; villages are more uniform.

## Peoples and NPCs

Mostly later; systems built now leave room.

- Fantasy races, each with its own culture, architecture and preferred
  biomes. Most are broadly human in their needs. One pale, bat-like race
  lives in caves; one fish-like race lives underwater.
- Most cultures get a fantasy twist; humans stay grounded so the player
  feels at home.
- NPCs are data in the shared population brain, one behaviour system for
  every agent.
- Households own buildings and objects through stable interactive ids
  (done); theft and trespass follow from ownership.
- Dialogue covers self, background and culture, following Punchy's
  character interactivity.
- Mines and chambers reserve NPC sockets; light kit can be carried through a
  hand socket (later).
- History is parameterised so ruins and landmarks can follow it (idea).

## Creatures

Built from reusable parts (legs, necks, heads, tails, ears, horns, wings)
parameterised by size and proportion. A species is a body plan plus
parameters in `content/creatures.json`, never new code. The priority is the
design system itself, including manual editing of creatures (next), over the
real-to-fantasy ratio.

| Group | Species | State |
|---|---|---|
| Real | deer, hare, boar, wolf, red fox, ibex, gazelle, pheasant, flying squirrel | done |
| Fantasy | fen wader, trundler, highneck, jackalope | done |
| Body tests | six-legged, centaur, biped | done |

Fantasy species stay plausible recombinations of real anatomy. Next and
later: habitat ranges per biome, day and night activity, predator and prey,
birds in flight, fish, cave fauna.

## Linkages

| Link | State |
|---|---|
| Climate to biome | done |
| Water and flatness to town site and tier | done |
| Biome to style family | now |
| Rain to erosion shape | now |
| Resources to town type | next |
| Biome to creature habitat | later |
| Culture to NPCs | later |

## Points of interest

Something worth walking toward should be visible from almost anywhere.

| Kind | Examples | State |
|---|---|---|
| Caves | chambers, tunnels, labyrinths, halls; ice, obsidian, crystal; skylights | done |
| Water | geysers, fumaroles, brine pools, waterfalls, canyon rivers | done |
| Natural landmarks | petrified forest, great mushroom, ancient tree, mesas, strata cliffs | done |
| Creature sites | spider nest, burrow colony | now |
| Built landmarks | temples, watchtowers, toll houses, windmills, burnt camps | done |
| Mines and trails | mine entrances on trails from a shared mine kit | now |
| Ruins and dungeons | kits on a shared grid placed as carve edits | later |
| Town landmarks | one per town, seen from far away | next |

## Known gaps

- No towns yet in desert, shrubland, alpine, tundra, wetland or mangrove.
- Siting ignores resources.
- No gatehouses or towers.
- Missing materials: adobe, roof tile, dressed stone, chitin.
- No terraces; roads and trails are benched into hillsides (`docs/ground-pads.md`), towns only level house plots.
