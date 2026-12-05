# Reuse audit: geometry and object definitions

Read-only audit of `src/Stabby.World`, `unity/Assets/Game` and `content/` at origin/main.
Scope: area 4 (geometry) and area 6 (object definitions).
Every finding has one class:

- **Shared**: already correctly shared.
- **Specialised**: legitimately specialised.
- **Duplicated**: duplicated implementation that should be consolidated.
- **Fragile**: fragile cross-system coupling.
- **Missing**: missing shared methodology to establish before adding more content.

Counts: Shared 8, Specialised 5, Duplicated 6, Fragile 13, Missing 5 (37 findings).

Paths are short: `W/` is `src/Stabby.World/`, `U/` is `unity/Assets/Game/`, `T/` is `tests/Stabby.World.Tests/`.
"Lane" means the in-flight building-styles branch, read only through its diff against origin/main.

## Summary

The structure path is in good shape. Every building and every landmark goes through one layout dispatch, one contact pass, one skirt rule and one mesh builder, and LOD and shadow answers for objects and creatures come from one `Detail.Rule`.

The weak point is what an object *is*. A shape is a bare integer. Category, grounding, collision, material family and far representation are inferred from that integer by range tests, hand-kept lists and shape comparisons in about 18 files, and three of those inferences are retyped as literal numbers in shaders with no parity check. The lane has already paid for this: it had to extend the hand list, three `== House` tests and the roof switch, and renumber its kit material twice.

The second weak point is landmark siting. Each landmark file carries its own probe radius, relief limit and float and bury tolerances, and its own copy of the check.

## Area 4: geometry

### What is shared and should stay as it is

| Id | Finding | Evidence | Class |
|---|---|---|---|
| A1 | One structure path for buildings, kit elements and all landmarks: shape dispatch, layout, ground contacts, mesh build. Landmarks are not a side path. | `W/Buildings.cs:24-68`, `W/Structures.cs:55-66`, `:90-106`, `:113` | Shared |
| A2 | One buried skirt rule and one contact stamp check, with floor and ceiling sides, for surface and cave pieces. | `W/Structures.cs:53`, `W/Objects.cs:1071-1108`, `T/ObjectTests.cs:72`, `T/CaveTests.cs:603` | Shared |
| A3 | One screen-size rule type for object kinds and creature bodies. | `W/ObjectDefs.cs:27`, `W/Creatures.cs:49-55`, `W/Detail.cs:313-319`, `T/DetailTests.cs:305`, `:145` | Shared |
| A4 | Part-level solid and shadow overrides resolve in one place and the view reads them. | `W/ObjectDefs.cs:284-285`, `U/Objects/ObjectView.cs:385`, `:1537` | Shared |
| A5 | Structure lights come from one emitter lookup, so camps, torches and lanterns share one light path. | `W/ObjectDefs.cs:270-282`, `W/Lanterns.cs:10-44`, `W/Campsite.cs:102`, `T/ObjectTests.cs:18`, `:32` | Shared |
| A6 | One eight-direction ground probe used by about 40 landmark and town call sites. Each call passes the literal `0.70710678f`; harmless, but it belongs inside the helper. | `ObjectField.FanDir` callers in `W/Bones.cs`, `W/Monument.cs`, `W/Towns.cs` and others | Shared |
| A7 | Part colours and kit colours are validated against the one material library. | `W/Materials.cs:374`, `:497-503`, `T/ObjectTests.cs:145`; inline colours in the kit shader are linted (`tools/Stabby.Lint/Linter.cs:80-81`) | Shared |
| A8 | Object spawn reach and tier rules derive from `Detail`; no fixed-metre thresholds found by grep in `U/Objects`, `U/Creatures`, `U/Grass` (bodies of the creature and grass files not read: unverified beyond grep). | `U/Objects/ObjectView.cs:388-389` | Shared |

### What is specialised and justified

| Id | Finding | Evidence | Class |
|---|---|---|---|
| L1 | One layout function per building or landmark shape. These are the unique silhouettes. | `W/Buildings.cs:24-68` and the per-landmark files | Specialised |
| L2 | Natural solids (rock, log, stump, columns, crystals, dripstone) have their own generators behind one dispatch. | `W/ObjectMeshes.cs:44-57` | Specialised |
| L3 | Foliage has its own generators and limb types. | `W/ObjectFoliage.cs:174`, `:216` | Specialised |
| L4 | A fallen log collides as a chain of columns plus a root plate; other natural objects as one post. The problem really differs. Its selection by shape id is finding X3. | `W/Objects.cs:1160-1198` | Specialised |
| L5 | Each landmark scores sites by its own terms (heat, woods, rise, shore). | `W/Fumarole.cs:94`, `W/Lodestone.cs:89` | Specialised |

### Repeated logic

| Id | Finding | Evidence | Class |
|---|---|---|---|
| X1 | At least five independent trig-free unit-circle helpers solve the same "direction k of n" problem: a Taylor-series turn, a stepped ring, a 16-entry table with half-step rounding, and private tables in foliage, ancient tree, cenotes, volcanoes and creatures. | `W/ObjectMeshes.cs:20-21`, `:233`, `:473`; `W/StructureKit.cs:33`; `W/Structures.cs:40-49`; `W/ObjectFoliage.cs:11-12`; `W/AncientTree.cs:131-137`; `W/Cenotes.cs:12`; `W/Volcanoes.cs:168`; `W/Creatures.cs:395` | Duplicated |
| X2 | The float and bury check for landmark pieces is the same expression in two files (`g < p.Y * size - FloatM \|\| g > (p.Y + p.Sy) * size - BuryM`) and in variant form in three more. | `W/Bones.cs:201`, `W/PetrifiedForest.cs:118`; variants `W/AncientTree.cs:166-172`, `W/FallenTree.cs:111`, `W/Shipwreck.cs:165`. Done 12-05 (card 4): bones and petrified forest call `PieceOffGround`; ancient tree and fallen tree call its one-sided form `PointOffGround` (`W/Objects.cs`); tolerances read from `placement.siteFit`. Shipwreck had no float or bury test, only hull sink geometry (now `ShipwreckSinkM`). | Shared |
| X3 | The Burst collision path picks column kind by the same shape tests as the engine-free path and carries its own copy of `Rotate`. No parity test was found (`T/RuntimeParityTests.cs` holds only the whole-world parity test; unverified that it covers columns). | `W/Objects.cs:1155-1208`, `U/Objects/ObjectColumns.cs:94-97`, `:174` | Duplicated |
| X4 | The ground-mode resolve expression exists twice on the Unity side. | `U/Objects/ObjectView.cs:1228`, `U/Objects/ObjectInstances.cs:453` | Duplicated |
| M1 | Site fit is one problem solved per file. Each landmark declares its own probe radius, relief limit and float and bury tolerance as code constants and runs its own probe loop. A new landmark copies a neighbour. Numbers legitimately differ; the method should not. | `W/AncientTree.cs:160`, `W/Bones.cs:176-188`, `W/FallenTree.cs:100`, `W/PetrifiedForest.cs:65-78`, `W/Shipwreck.cs:7`, `:223-251`, `W/Fumarole.cs:79-94`, `W/GreatMushroom.cs:52-66`, `W/Lodestone.cs:70-85`, `W/LoneInn.cs:60`, `W/Monument.cs:133-145`, `W/Overlook.cs:45`, `W/SaltTower.cs:80`, `W/Watchtower.cs:142-156`, `W/Discoveries.cs:15-18`, `:965`, `:1029` | Missing |
| M3 | Distance representation exists only for foliage. The view grants impostors only when the shape is foliage, so a kind's impostor threshold is silently ignored for anything else, and structures have no representation past their last merged tier. Towns are about to grow and far views are a stated aim. A far-settlements lane may address this (unverified). | `U/Objects/ObjectView.cs:384`, `:1539` | Missing |

Not examined, so not classed: whether `Dome` (`W/ObjectMeshes.cs:589`) and `DomeMesh` (`W/StructureKit.cs:270`), or `Tube` (`W/ObjectFoliage.cs:174`) and `TubeMesh` (`W/StructureKit.cs:209`), repeat one another; whether the three vertex builders (`Builder`, `WoodBuilder`, the foliage output type) could share a base; why players always cast shadows outside `Detail` (`U/Presentation.cs:105-115`); the wall tier test at `W/Structures.cs:144`; streaming and lifecycle code (`ObjectChunks`, `ObjectInstances`, `MeshBatch`).

## Area 6: object definitions

A shape is an integer 0..71 with a parallel name array (`W/ObjectDefs.cs:42-43`). There is no per-shape record. The table lists each property that is inferred instead of stated.

| Id | Inference | Evidence | Descriptor field that replaces it | Crosses into HLSL | Class |
|---|---|---|---|---|---|
| F1 | Category by id range and hand list. `IsStructure` is two ranges plus about 20 `==` terms; the 9..31 range makes hot spring, mushroom, fairy ring, geyser and mud pot structures by position. Canopy, foliage, fixture, dungeon, mine and stone are similar. The lane had to append its new shape to the list. | `W/ObjectDefs.cs:44-50` | `category` (set of flags) | no | Fragile |
| F2 | The raw shape id is written into colour alpha for non-stone parts; the shader tests it against log and stump ids. Any reorder of shape ids changes bark and end-grain rendering silently. | `U/Objects/ObjectView.cs:310-316`; `U/Resources/Object.shader:120`, `:827` | `surface` (bark, end grain, plain) | yes | Fragile |
| F3 | Alpha bands for glow, ice and own-stone are C# constants and are retyped as literals in the shader. No shared include, no test. | `U/Objects/ObjectView.cs:308`; `U/Resources/Object.shader:678-749` | generated constants from one source | yes | Fragile |
| F4 | Kit material codes are C# constants split over two files with gaps, matched in the shader by a chain of literal `mat ==` tests, literal palette indices, and a range test (codes 7..10) that selects ground-following. The lane's new material moved from 13 to 14 across two merges and resized the palette arrays by hand. The existing kit lint checks inline colours only. | `W/StructureKit.cs:7`, `W/Campsite.cs:7`; `U/Resources/Object.shader:108`, `:148-213`, `:350-634`, `:735` | `material family` record: code, palette base, follows-ground flag | yes | Fragile |
| F5 | Foliage vertex `uv.w` bands select spruce, leaf and impostor branches. The C# writer was not located (unverified). | `U/Resources/Foliage.shader:174`, `:242`, `:259-261`, `:312`, `:405`, `:415`, `:476` | generated constants from one source | yes | Fragile |
| F6 | Ground mode (contact, dungeon, field) is chosen in the view from `Shape == Dungeon` and `IsStructure && !IsCave`. | `U/Objects/ObjectView.cs:85`, `:379` | `grounding mode` | passed as a mode | Fragile |
| F7 | The draw material (three exist) is chosen in the view by shape predicates. | `U/Objects/ObjectView.cs:300-302`, `:410` | `material family` | no | Fragile |
| F8 | Pieces that need no ground contact are a hand list: dungeon, mine, wall torch, hanging lantern, hand torch. The contact check fails loudly if a new hung piece is forgotten, so the cost is friction, not silent error. | `W/Structures.cs:74` | `grounding mode` (ground, hung, carved, carried) | no | Fragile |
| F9 | Bridges are exempted by shape from seat levelling and from the sea and water checks. A second spanning object (pier, stilt house, aqueduct) would need the same two edits. | `W/Objects.cs:900`, `W/ObjectChecks.cs:97` | `grounding mode` (spans) and `contact behaviour` (may stand in water) | no | Fragile |
| F10 | "House" is identified by `Parts[0].Shape == House` in town checks and placement. The lane widens each test with `\|\| TownBuilding`. District hierarchy will add more building types. | `W/ObjectChecks.cs:425`, `:457`, `:469`, `W/Towns.cs:324` | `category` (dwelling, civic) plus a town slot or role field | no | Fragile |
| F11 | Rain shelter extents are a switch over seven shapes with hard-coded half extents and heights, not derived from the layout that builds the roof. The lane maps every town-building role and style onto the house extents. | `W/Shelter.cs:79-85` | `shelter` extents emitted by the layout | no | Fragile |
| F12 | Landmark kinds are three parallel arrays (names, stream names, integer constants) beside the shape ids and the placement `Discovery` number. | `W/Discoveries.cs:10-12` | one landmark registry row | no | Fragile |
| F13 | Kind policy is tested by the literal kind name "structure" in validation and density scaling. | `W/ObjectDefs.cs:231`, `:465`, `:489`, `src/Stabby.Content/ContentLoader.cs:772-776` | a kind flag in content | no | Fragile |
| X5 | "Tree" is `Broadleaf \|\| Conifer` in three files (date palm excluded each time), separate from `IsCanopy`; canopy heights key on the same two shapes. | `W/Discoveries.cs:510`, `W/Materials.cs:195`, `W/WorldChecks.cs:314`, `W/ObjectDefs.cs:235-248` | `category` (tree) | no | Duplicated |
| X6 | Dungeon pieces have four switches in one file (build, cells, half extents, links) plus two more elsewhere. One row per piece would hold all four. Low priority. | `W/DungeonLayout.cs:140-145`, `:160-170`, `:186-187`, `:214-225`, `:280`, `W/Dungeon.cs:15-28`, `W/MineKit.cs:17-19` | a piece table | no | Duplicated |
| M2 | Per-shape layout facts live outside the layout: seat is a chain keyed on shape, unit scale is an argument in the dispatch switch, column expansion and collision kind are chosen by shape. `StructureLayout` already carries door, columns, contacts and lights, so it is the natural owner. | `W/Buildings.cs:18`, `:24-68`, `W/Structures.cs:51` | `seat`, `unit`, `collision` on the layout | no | Missing |
| M5 | The lane encodes style and role in the variant index by arithmetic (`variant < 16`, `(variant - 16) / StyledHouses`, `role * Styles + style`), and checks decode it the same way. Kit families with several options per slot will multiply this. It is a new inference-from-number being introduced now. | lane `W/BuildingStyles.cs:7-36`, lane `W/ObjectChecks.cs` town check | a structured variant key (style, role, plan, roof) | no | Missing |
| M4 | No test asserts that every landmark type obeys the same boundary rules. Landmark tests are one per type and assert that type's own siting (`T/DiscoveryTests.cs:284`, `:306`, `:330`, `:372`, `:414`, `:436`, `:458`, `:589`). The shared sweep checks in `W/ObjectChecks.cs` do apply to every placed object; whether they cover road, water and town clearance for each landmark was not confirmed (unverified). | see left | a landmark-by-rule test matrix | no | Missing |

## Inheritance and integration completeness

Columns: what the system implements itself; shared systems it consumes; policies it must obey and whether it does; neighbours it must meet; tests.

| System | Own work | Consumes | Policy status | Boundaries | Tested |
|---|---|---|---|---|---|
| Landmarks as a group (monument, watchtower, sunken temple, fumarole field, great mushroom, lodestone, petrified forest, burnt camp, shipwreck, bones, salt tower, overlook, lone inn, fallen tree, ancient tree) | Layout function, site scoring | A1 structure path, A2 skirt and contact, A3 rule, A5 lights, A6 probe, A7 library | Material, shadow tier, LOD, collision columns: inherited through the structure kind. Grounding: inherited for contact, but float and bury tolerance and site relief are per file (M1, X2). Distance representation: none (M3). | Terrain (probe), roads and towns (`W/Objects.cs:852`, `:861`), water (`W/ObjectChecks.cs:97`) | Siting per type in `T/DiscoveryTests.cs`; feature-pass against final field `:55`; contact `T/ObjectTests.cs:72`. No cross-type boundary matrix (M4). Far view: none. |
| Pieces with own float and bury rule (bones, petrified forest, ancient tree, fallen tree, shipwreck) | Scatter of pieces over uneven ground | As above | Each re-implements the piece-to-ground check (X2) | Terrain under each piece, shore for shipwreck | `T/DiscoveryTests.cs:372`, `:414`, `:458`, `:589`; the tolerance itself is checked only by each file's own fault code |
| Structure kit and buildings (house, inn, stall, well, hut, walls) | Piece composition per building | A1, A2, A3, A4, A5, A7 | All inherited. Shelter extents are not (F11). Role and style identity is by shape and variant arithmetic (F10, M5). | Town plots and lanes, door to lane, roads, rain shelter | `T/StructureTests.cs` (merge per tier, skirt, columns, walkers blocked, level seats), `T/TownTests.cs` (sites, doors face lane), `T/InnTests.cs`, `T/ShelterTests.cs`. Far view of a town: none. |
| Bridges | Span layout | A1 path, kit materials, columns | Exempt by shape from seat and water rules (F9); otherwise inherited | Road at both ends, water below, banks | `T/RoadTests.cs:66`, `:76` (span limits, spacing). Deck-to-road height join: no test found (unverified). |
| Camps (campsite, burnt camp, hermitage) | Site blueprint of kit elements | A1, A5 (fire pit light inherited), nested elements | Inherited. Ash, ember and char material codes sit in a second file (F4). | Forest edge, rivers, terrain | `T/DiscoveryTests.cs:96`, `:352`; `T/ObjectTests.cs:32` |
| Ancient tree, great mushroom | Unique trunk, cap and root geometry built as structure layouts | A1, A2, A3 | Built as structures, so no wind and no impostor: the foliage far path does not apply to them (M3). Ancient tree has a private turn table (X1). | Surrounding forest canopy, terrain mound | `T/DiscoveryTests.cs:306`, `:458`. Blend with neighbouring trees at distance: none. |
| Ordinary vegetation and rocks | Mesh generators | A3, A4, impostor path, wind | Inherited through kind. Category by id range (F1); tree predicate copied (X5). | Terrain, town clearing, banks | `T/ObjectTests.cs:331`, `:624` |
| Creatures | Body mesh, animation, brain | A3 (`Detail.Rule`), shared crossfade | LOD and shadow thresholds inherited and tested. Material library, collision and contact for creatures were not read (unverified). | Terrain, spawn plan | `T/DetailTests.cs:145`, `:305`; `T/CreatureTests.cs` |
| Cave set pieces (dripstone, columns, crystals, dungeon and mine kits) | Natural generators; grid-snapped kit pieces | A2 with ceiling stamps, A3, A5 | Ground mode chosen by shape in the view (F6); ungrounded list by hand (F8); piece facts in parallel switches (X6) | Cave floor and ceiling, carve edits, surface mouths | `T/CaveTests.cs:603`, `T/DungeonTests.cs`, `T/DungeonLinkTests.cs`, `T/MineTests.cs` |

Common gap across every row: nothing tests the transition to the far view, and no test ties C# codes to shader literals.

## Proposed cards

Smallest and highest leverage first. None changes generated output unless stated; each should prove that by unchanged world hashes.

1. **Shader code parity lint (S).**
   Shares: one C# source for kit material codes, palette indices, alpha bands and the shape ids the shader reads. First step is a lint only: a test reads `Object.shader` and `Foliage.shader` and fails when a literal disagrees with the C# constant. Precedent for a test reading a shader exists (`T/BiomeBorderTests.cs:117`, `T/WaterSwellTests.cs:205`).
   Reach: all kit materials including ash, ember and char from the second file; glow, ice and own-stone bands; log and stump ids.
   Stops divergence: the lint itself. Follow-up, not this card: emit a generated include.
   Stays specialised: each material's shader branch.
   Coordination: land after the lane merges, or include its code 14.

2. **Shape descriptor table (S to M).**
   Shares: one row per shape (category flags, grounding mode, surface, collision kind) beside `ShapeNames`. The seven `Is*` predicates become lookups; the tree predicate (X5), ungrounded list (F8), bridge exemptions (F9) and the view's ground-mode and material choices (F6, F7) read the row.
   Reach: all 72 shapes; prove with a test that the new lookups equal the old predicates for every id before the old bodies are deleted.
   Stops divergence: a test that every shape has a row, and a lint rule rejecting new range comparisons on shape ids outside the table.
   Stays specialised: the layout and mesh dispatch (L1, L2).
   Coordination: the lane adds shape 69; rebase onto it.

3. **Unity-side dedupe of ground resolve and collision kind (S).**
   Shares: one function for X4; `ObjectColumns` takes collision kind from the descriptor of card 2 and the engine-free `Rotate`.
   Reach: structures, logs, posts.
   Stops divergence: a parity test comparing Burst columns with engine-free columns for one chunk per kind.
   Stays specialised: the Burst data layout.

4. **Site-fit record and one piece-to-ground check (M).**
   Shares: a `siteFit` record in each landmark's placement (probe radius, relief limit, float and bury tolerance), one relief probe and one fault function in `ObjectChecks` (rule 4).
   Reach: bones, petrified forest, ancient tree, fallen tree, shipwreck first (X2), then monument, watchtower, lodestone, great mushroom, fumarole field, lone inn, overlook, salt tower. Numbers move to content unchanged.
   Stops divergence: the shared check runs for every placed landmark in the sweep; a lint rule rejecting new `*ReliefM` or `*BuryM` constants outside content.
   Stays specialised: scoring terms (L5) and piece scatter.
   Status 12-05: done for the five X2 landmarks. `placement.siteFit` (probeM, reliefM, floatM, buryM) in `content/objects.json`; `ObjectField.Relief` is the one probe, used by each Fit and by `WorldChecks.SiteFitFault`, which the discovery sweep runs for every placed landmark with a siteFit. Lint rejects new `*ReliefM`, `*BuryM`, `*FloatM` consts; the 18 left are allowlisted. Monument, watchtower, lodestone, great mushroom, fumarole field, overlook and salt tower interleave the relief test with rise or rim scoring, and lone inn shares the generic Fitness loop with rise terms, so moving them was not mechanical; they are listed as debt. Baked seeds 1 and 3 match byte for byte except the ground-bake cache key, which hashes `objects.json`.

5. **Layout-owned facts: seat, unit, shelter (M).**
   Shares: `StructureLayout` reports its seat and its roof extents; `Shelter` reads them; the seat chain and roof switch go away for built shapes.
   Reach: house, inn, hut, stall, and every lane style and role (which today borrow the house extents).
   Stops divergence: a test that the shelter volume lies under roof pieces for every structure variant.
   Stays specialised: tree canopies keep their own shelter template.
   Coordination: after the lane merges; it edits the same switch.

6. **Structured variant key for building families (M).**
   Shares: a small record (style, role, plan, roof) with one encode and one decode, replacing index arithmetic in generation and checks (M5, F10).
   Reach: houses and town buildings in all five styles; town checks.
   Stops divergence: a round-trip test over every variant; lint on bare `variant <` comparisons.
   Stays specialised: each style's piece choices.
   Coordination: best done inside or directly after the lane, before kit families add option slots.

7. **Landmark registry and boundary test matrix (M).**
   Shares: one row per landmark (id, name, stream, shape, site-fit) replacing the parallel arrays (F12), and one test that runs each registered landmark through the same road, water, town and contact assertions (M4).
   Reach: all 27 discovery kinds.
   Stops divergence: a new landmark with no row, or failing a shared boundary rule, fails the matrix.
   Stays specialised: per-type siting tests.

8. **One unit-circle helper (S, low urgency).**
   Shares: `Dir(k, n)` for mesh and layout code (X1).
   Reach: only call sites whose tables already produce bit-identical values; the rest are left alone, because changing vertex positions changes generated output and is not worth a version bump.
   Stops divergence: lint on new private cosine tables in `W/`.
   Stays specialised: the Taylor-series turn where n is arbitrary.

Not carded: far representation for structures and towns (M3) needs a design decision and may belong to an existing lane; the dungeon piece table (X6) can wait until the dungeon kit next grows.
