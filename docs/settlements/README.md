# Settlements: design index

Authored design for towns and cities. Later cards implement these pages; none of this is built unless a page says "exists".
The aim: every settlement is planned top down, grows from its land and its resource, and reads as its own place on first sight.

## Hierarchy

| Level | What it decides | Page |
|---|---|---|
| Type | Resource, terrain needed, layout rule, landmark, style bias | `types/*.md` |
| City / town | Tier, footprint, district list, wall line, one style draw | this page, `styles.md` |
| District | Role, where it sits against water, slope and the other districts | `districts.md` |
| Block and street | Street network fitted to contours and water; blocks are the land between streets | `pieces.md` |
| Plot | Frontage on a street, depth, ground work under it | `pieces.md` |
| Building | Role (house, inn, smithy ...) built from the style's kit options | `styles.md` |
| Kit | Shared structure kit parts and materials | `styles.md` |

Each level is a blueprint drawn from its own `Rng.Stream`, nested kit -> building -> plot -> block -> district -> town, as rule 11 in `CLAUDE.md` already requires for kit -> building -> site -> town.

## Slope classes used on every page

Taken from constants that already exist, so pages and code share one vocabulary.

| Class | Grade | Source today |
|---|---|---|
| Flat | under 6% | `inn` `slopeMax` 0.06 |
| Gentle | 6-10% | `house` `slopeMax` 0.1 |
| Moderate | 10-25% | `RoadGrade` 0.25 in `Roads.cs` |
| Steep | 25-70% | `TrailGrade` 0.7 |
| Stair | 70-110% | `StairGrade` 1.1 |
| Cliff | over 110% | nothing walks it |

Relief means height range on a 150 m ring, as `TownFlatM` / `TownFlatRingM` in `Towns.cs` measure it today.

## What exists today

| Area | Exists | Where |
|---|---|---|
| Tiers | hamlet, village, town, city, chosen by site quality with share caps | `Towns.cs` `TownPlans`, `content/objects.json` `towns` |
| Siting | Town landmarks are scattered on land by the sketch; quality adds a point each for river within 250 m, sea within 600 m, flat relief, and two neighbours within 6 km | `Sketch.cs` `RandomLandmark`, `Towns.cs` `SiteQuality` |
| Layout | One centre, a main lane (straight, bend, tee, fork, cross) with side lanes, houses stepped along both sides, a plaza ring and a market square ring. On a hillside the lanes are house rows instead (`districts.md`, House rows) | `Towns.cs` `TownLanes`, `LayTown`; `HouseRows.cs` `RowLanes` |
| Orientation | Main lane follows the nearest river, else the contour above 3% grade. House rows, from 8% across the core, always follow the contour | `Towns.cs` `Orient`, `HouseRows.cs` `HillAxis` |
| Outline and wall | `TownRadius` and a 16-ray budget that stops at rivers, shore, cliffs and steep grade bound placement only. After buildings and plots are placed, the outline (`TownPlan.Edge`) hugs them: per ray the farthest member, lane or plaza plus a tier-scaled margin, smoothed against its neighbours; a ray within 10 m of a terrain stop runs to it and stays closed. The wall follows the outline on its open sides, in the style material, on town tier, mine towns, hubs and terrain-shaped towns; `CheckTowns` fails members across the outline, ring walls on closed sides or in water, and outlines over 3x the hull area of their members | `Towns.cs` `Outline`, `Hug`, `OutlineWall` |
| Buildings | `house` (16 variants), `inn` (3), `market-stall`, `well`, paddock walls, post lanterns | `Buildings.cs`, `StructureKit.cs`, `Structures.cs` |
| Roads | Dirt roads, fords, lanes, tunnels, bridges over wide rivers, trails with stair segments | `Roads.cs`, `RoadBridges.cs` |
| Checks | `CheckTowns`, `CheckSites`, `CheckRoads` | `ObjectChecks.cs` |
| Size | The largest tier is 16-26 houses on 72 m lane arms: about 30 buildings, roughly 200 m across | `content/objects.json` |

## Gaps

| Gap | Detail |
|---|---|
| No district, block or plot layer | The planner is one circle round one centre |
| No ground work | `FeatureEdit` in `Features.cs` has add and carve shapes for natural features only. There is no level, terrace or cut-and-fill edit. Buildings are rejected on slope instead of the ground being shaped |
| Resource-blind siting | `SiteQuality` does not read mines, river size, harbour shelter, road crossings or slope class |
| No town types | Every town is the same recipe at four sizes |
| Layout principles | Width tiers, alleys, junction squares and district edges are still missing; see `districts.md` Layout principles |
| No quay, pier, in-town bridge, in-town stair, gatehouse or wall tower | Bridges exist only on roads over wide rivers; stairs only as a trail segment kind |
| Styles are code | House parts are functions in `Buildings.cs`. Styles as data exist only for dungeons (`styles`: `crypt`) |
| Missing materials | No adobe, roof tile, dressed stone or chitin in `content/materials.json` (`aged-bone` exists) |
| Biomes | Towns are limited to six biomes; desert, shrubland, alpine, tundra, wetland and mangrove have none |
| Spacing constants | `TownSpaceM` 400 and the 400 m discovery clearance assume a small town |

## Stages and size

The target is a capital on the order of Novigrad in The Witcher 3. It is reached in stages; each stage ships only when the settlement view passes `tools/perf/density-budgets.txt`.

| Stage | Largest settlement | Footprint | Buildings | Districts | Wall |
|---|---|---|---|---|---|
| 0 (today) | city tier | ~200 m across | ~30 | 1 | circle |
| 1 Fitted town | town | 250-300 m | 40-60 | 2-3 | follows outline |
| 2 Large town | large town | 350-450 m | 100-150 | 4-5 | one ring, 2-3 gates |
| 3 Small city | city | 550-650 m | 250-400 | 6-7 | ring plus outer suburb |
| 4 Capital | capital | 800-1000 m | 600-1000 | 8-10 | inner and outer ring |

Smaller tiers keep roughly today's counts; only the top one or two settlements per map climb the stages.

### What the budgets allow now

From `docs/perf/density-baseline.md`: the settlement view is already the costliest view. At 1x it draws about 53k instances against a 61k budget and about 30k shadow instances against 36k, with a stage 0 city in frame. Structures are not scaled by the density setting, so every added building is a fixed cost on top.

- **Stage 1 is plausible on today's budgets**, because it roughly doubles a small part of the frame. It must be confirmed by the first stage 1 card reporting the settlement view against the budgets; no page here claims a measured per-building cost, because none has been measured.
- **Stage 2 needs a cheap far form first** (the `b/far-settlements` row in `ROADMAP.md`): buildings beyond a screen-size threshold must collapse to one merged mesh per block, not one instance per part.
- **Stage 3 and 4 need more**: per-block merged meshes at mid range, interiors and furniture that only exist near the player, shadow casters limited to block shells, and the travel memory figure brought back under its budget (the baseline's later notes show native memory still above it). Wall-enclosed streets also need occlusion to pay off, which does not exist yet.

Each stage row above is a guess to be corrected by measurement. A stage card that fails its budget lowers the counts; it does not raise the budget.

## Build order

Each card fits one lane. Cards that change world output bump `WorldConfig.GeneratorVersion` and extend `CheckTowns`. Every card that adds buildings reports the settlement view against the density budgets in its handoff, so no separate measuring card is needed.

### A. Foundations

| # | Card | What it does | Modules | Depends on |
|---|---|---|---|---|
| A1 | `ground-pads` | One shared ground-edit shape: level a pad or strip to a target height with a battered or walled edge. First consumer is a house plot on gentle ground | `Features.cs`, `EditGrid.cs`, `WorldChecks.cs` | none |
| A2 | `town-blueprint-data` | Town type, district list and piece parameters as data; today's four tiers re-expressed with no change in output | `content/objects.json`, `ObjectDefs.cs`, `ContentLoader.cs`, `Towns.cs` | none |
| A3 | `style-data` | Building styles as data: family plus option slots, read by the building functions; today's houses become the timber family | `content/objects.json` `styles`, `Buildings.cs`, `StructureKit.cs` | `b/building-styles` merged |
| A4 | `kit-diversity` | A handful of options per slot (door, window, pillar, plan, roof form, roofing pattern, trim), a per-building seeded draw, and a rule that neighbours do not repeat a combination. Matches the ROADMAP row "Kit diversity within a style" | `Buildings.cs`, `StructureKit.cs`, `content/objects.json`, `ObjectChecks.cs` | A3 |

### B. Planning top down

| # | Card | What it does | Modules | Depends on |
|---|---|---|---|---|
| B1 | `town-streets` | Street network replaces lane arms: a spine fitted to river, shore or contour, cross streets, blocks as the land between | `Towns.cs` (split out a streets file), `Roads.cs` lane segments | A2 |
| B2 | `town-plots` | Blocks divide into plots with frontage and depth; buildings are chosen by plot size, replacing slot stepping | `Towns.cs` `LayTown`, `ObjectSites.cs` | B1 |
| B3 | `town-districts` | District roles claim blocks by the siting rules; sites come from the district, not the tier | `Towns.cs`, `content/objects.json` | A2, B2 |
| B4 | `town-resource-siting` | Per-type site scores (river power, harbour shelter, mine distance, crossing, slope class) replace the single quality number; town landmarks move to the best-scoring spot | `Towns.cs` `SiteQuality`, `Sketch.cs`, `Mines.cs`, `Roads.cs` | A2 |
| B5 | `town-landmark` | One landmark plot per town, sited by type, streets aimed at it | `Towns.cs`, `content/objects.json` | B2 |
| B6 | `town-walls-gates` | Wall follows the district outline; gatehouse and towers from the kit; gates where streets leave | `Towns.cs` `RingWall`, `Structures.cs` | B1, B3 |

### C. Ground work

| # | Card | What it does | Modules | Depends on |
|---|---|---|---|---|
| C1 | `town-terraces` | Retaining walls and terraces under plots on moderate and steep ground | `Features.cs`, `Structures.cs` wall run, `Towns.cs` | A1, B2 |
| C2 | `town-stairs` | Stair and walkway cuts between street levels, using the trail stair rule | `Roads.cs`, `Towns.cs` | A1, B1 |
| C3 | `town-bridges` | Road bridge rule extended to in-town streets and narrower water | `RoadBridges.cs`, `Bridge.cs`, `content/objects.json` `roads` | B1 |
| C4 | `town-quay` | Quay edge and piers on sea, lake and river banks | `Features.cs`, `Structures.cs`, `content/objects.json` | A1, B1 |

### D. Styles and buildings

| # | Card | What it does | Modules | Depends on |
|---|---|---|---|---|
| D1 | `style-adobe` | Adobe family: materials, option tables, flat and vaulted roofs | `content/materials.json`, `content/objects.json`, `Buildings.cs` | A4 |
| D2 | `style-carved-stone` | Carved stone family | same | A4 |
| D3 | `style-bone` | Exoskeleton and bone family | same | A4 |
| D4 | `role-buildings` | Mill, warehouse, boat shed, smelter, counting house, on top of the roles `b/building-styles` adds | `Buildings.cs`, `content/objects.json` | A3 |
| D5 | `town-style-draw` | Each town draws one family and one option subset; region and resource bias the draw | `Towns.cs`, `content/objects.json` | A4, A2 |

### E. Types (one card each, data plus the signature piece)

| # | Card | Depends on |
|---|---|---|
| E1 | `type-valley` | B3, B4 |
| E2 | `type-crossroads` | B3, B4 |
| E3 | `type-river-mill` | B4, C3, D4 |
| E4 | `type-harbour` | B4, C4, D4 |
| E5 | `type-mining` | B4, C1, D4 |
| E6 | `type-mountainside` | C1, C2, B4 |
| E7 | `type-cliffside` | C1, C2, C3 |
| E8 | `type-capital` | all of B, F2 |

### F. Scale

| # | Card | What it does | Modules | Depends on |
|---|---|---|---|---|
| F1 | `town-stage-1` | Raise the top tier to stage 1 counts; town spacing and discovery clearance scale with radius | `content/objects.json`, `Towns.cs`, landmark modules that use the 400 m clearance | B3 |
| F2 | `town-far-form` | One merged far mesh per block, continuing `b/far-settlements` | viewer object drawing, `Structures.cs` LODs | B2, `b/far-settlements` |
| F3 | `town-stage-2` | Stage 2 counts | content | F1, F2 |
| F4 | `town-near-only-detail` | Interiors, furniture and small props exist only near the player | viewer residency, `Buildings.cs` | F2 |
| F5 | `town-stage-3`, `town-stage-4` | One card per stage | content | F4, B6 |

Suggested first wave, in parallel: A1, A2, A3. Second: A4, B1, B4. Valley and crossroads are the first types because they need no ground work.

## Pages

- `types/_template.md` and one page per type in `types/`
- `styles.md` - style families, option tables, the per-town and per-building draw
- `pieces.md` - district, block, street, square, landmark plot, wall and gate, terrace, stair, bridge, quay
- `districts.md` - roles, siting rules, tiers

## Open questions

1. Is stage 4 one capital per map, or may two or three maps-worth of large cities share a world?
2. Should stage 1 ship on all towns at once, or only on one type first so the look can be judged?
3. Is it acceptable for towns to appear in the six missing biomes only once their style family exists?
