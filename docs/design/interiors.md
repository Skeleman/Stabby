# Interiors as in-place cells

Status: design (12-20). Nothing here is built.

## Goal and non-goals

- Goal: building interiors stand in the open world, behind real doors and windows. They are loaded near the player or when one of their openings is in view, they hold real items with stable ids, and their lights rank only when they can be seen.
- Non-goals: separate interior scenes or teleporting through doors. Mines and dungeons stay carve edits in the solid field (rule 2). Interiors of buildings that have no anchor id yet (the lone inn, toll houses) wait for the stable-ids follow-up listed below.

## Today

- `Buildings.cs` `Interior()` adds the inn's bar, mugs, shelves, barrels, crates and seating as boxes inside the inn's `StructureLayout`. They are part of the pooled variant mesh, so they draw whenever the shell does, and none of them can become an item.
- It draws from the inn's own `rng` after `Hearth()`, so the interior and the shell share one random sequence.
- `StructureLayout` already knows the door (`DoorX`, `DoorZ`, cached by `Structures.Door`). `InnWall` marks window bays (kind 2). Nothing records rooms or openings as data.
- Lights rank in `LightBudget.Rank` by screen pixels and importance (`Lights.cs` `ScoreJob`). Nothing marks a light as indoors, so a hearth behind a wall competes with street lamps for the 12 unshadowed slots.
- `RoofSource` and `CaveDark` darken under roofs and in caves. That is the one darkness rule today.
- Settlements card F4 (`town-near-only-detail`) asks for the same thing for stage 3 and 4 towns. This page is that card's design.

## Data

Three records. Templates and contents are baked. Activation is derived each frame. The host stores nothing extra for interiors: what players change lives in the item store (`item-store.md`).

**`InteriorTemplate`**: one per building variant, baked once, shared by every building of that variant (a blob).

| Part | Fields | Bytes |
|---|---|---|
| `Room` | box min and max on the template's room axes (6 floats), floor index, openness (share of the wall area that is opening, quantised to a byte) | 28 |
| `Portal` | centre (3 floats), half width and half height (2 halves), facing (byte, 16 directions), kind (door, window, arch, stair), room A, room B (255 means outside) | 24 |
| `Slot` | position (3 halves), yaw (byte), role (bar, shelf, table, bed, hearth, chest, hook ...), room, flags | 12 |
| `RoomLight` | position (3 halves), light kind (byte), room | 8 |

The template header holds the room axes (cosine and sine of the first room's yaw), so a yawed building such as the hermitage hut keeps tight room boxes. Portals and slots stay in variant space; `Structures.ToRoom` turns a point onto the room axes. Every shape in `Structures.InteriorShapes` gets a template when its layout records a room; open buildings (smithy shed, shrine court, market square) record none.

An inn template has about 3 rooms, 8 portals, 60 slots and 3 lights, so about 0.9 KB. About 100 variants (house 16, inn 3, town building 30, plus room for growth) make about 90 KB in total, whatever the number of buildings.

**`InteriorContent`**: one list per building, baked into an interior pack, keyed by the building's anchor id.

| Field | Bytes |
|---|---|
| slot index (also the anchor `slot` field, 1-255) | 1 |
| def key (`objects.json` key) | 2 |
| variant | 1 |
| count (stack size for items that stack) | 1 |
| flags (container, owner-locked, lit) | 1 |

That is 6 bytes per line. About 60 lines per building makes 360 bytes. The id of each line is the building's anchor with its own slot, so no id is stored. Contents are drawn from `Rng.Stream(anchor, "interior")`, a new stream that is independent of the shell's random sequence.

**`CellState`**: client-side only, derived per frame and never saved. It holds the anchor, the want (0 to 1 after the shared crossfade), the prefetched flag and the active room mask: 16 bytes for each building near the player.

**Rule 16 figures.** These are estimates. They assume about 2,500 buildings at 2048: a 1,000-building capital, two 300-building cities and about 20 towns and villages at today's counts.

| Item | Disk at 2048 | Memory | Occupancy | Per 4x side |
|---|---|---|---|---|
| Templates | about 90 KB | about 90 KB native blob | every variant | x1 |
| Contents | about 0.9 MB raw, about 0.3 MB packed | packed bytes resident (0.9 MB); instances only for active cells | buildings only | x1. The map area is fixed, so towns scale with landmarks, not with Size |
| Cell state | none | about 16 B for each of up to about 200 cells near the player | near player | x1 |
| Instances | none | about 152 B GPU per active part: 30 active cells x 60 parts is about 0.3 MB | near player | x1 |

The variant mesh gets smaller, because interior boxes leave it.

## Flow

1. **Bake (gen time only).** `Structures.Layout` emits the template beside the shell. Kit wall functions (`InnWall`, `Panel` and later the house walls) write a `Portal` for every door and window bay they place. Room boxes come from the frame the layout already uses. The ground bake writes the templates, then one content list per anchored building. Play never runs a layout or content generator, so regeneration is exact by construction: contents are read, not regenerated.
2. **Activation (client, Burst job, each frame).** For each building in the area grid static layer near the camera (`area-grid.md`):
   - Wanted when the camera is inside the building's footprint, or when any portal passes the `interior` kind's screen-size threshold (`Detail.ScreenSize` of the portal size over its distance) while facing the camera and inside the frustum.
   - Prefetch uses the same rule with a lower threshold: unpack the contents into staged instances, but do not draw them.
   - Tiers switch with `Detail.Hysteresis`, and the shared crossfade (`Detail.CrossfadeSeconds`) fades contents in.
3. **Presentation.** Active contents draw as ordinary `ObjectInstances` BRG instances of their defs (table, bench, barrel, crate already exist as kit objects). Spawning runs within `FrameBudget`. Interactive lines get an entity only while live, as other interactive objects do.
4. **Host.** The host never activates cells. To check a grab it reads the baked content line for the id, then the item store record (`item-store.md`). Unloaded rooms therefore need no host state beyond the item store. NPCs inside are placed from their schedule (`npc-schedules.md`).
5. **Network.** Nothing new crosses the network. A cell lies inside its building's area cell, so the item deltas of that area cell carry interior changes too.

## How each known risk is answered

| Risk | Answer |
|---|---|
| Empty rooms seen through windows | Windows draw a stand-in until the cell is active: a shader-only interior-mapping room (parallax box from the room's size, tinted by role and lit by `RoomLight` glow). Activation crossfades the stand-in out and the contents in through the shared crossfade. At distance the stand-in is all that is ever drawn. |
| Load hitch at the door | Prefetch starts at the lower portal threshold, well before the door. Spawning is budgeted per frame. A `late cell` counter counts activations that were not staged when the camera crossed a portal. |
| Exact regeneration | Contents are baked, not regenerated. A GeneratorVersion bump rebuilds the pack. Anchors keep ids stable across it (`stable-ids.md`). |
| Host state for unloaded rooms and NPCs | Unloaded only means not drawn. Item records and NPC deviations are host state independent of cells. |
| Lighting across doorways | `RoomLight` emitters carry their building and room. `LightBudget` importance is multiplied by cell visibility: 1 when the camera is in that building, otherwise the crossfaded portal weight. Lights of inactive cells are never candidates. Interior light leaving through a window is the window's glow tier, not a real light. Sky light entering uses room openness, read by `RoofSource`, the one darkness rule. |

## Shared systems reused

- Rule 12: portal thresholds are a new `interior` kind in `content/objects.json` `kinds`, with its own geometry, fade and prefetch thresholds. The kind needs no fixed distance and no new crossfade.
- Rule 11: contents are kit objects from the one library, drawn on the shared instance path. Interiors are a nested blueprint (template inside the building, building inside the site).
- Rule 16: buildings are found through the area grid static layer. Contents are sparse per building, never per world cell.
- Stable ids: the anchor `slot` field (1-255) is the content line. Containers among the contents are item-store containers.
- Lights: one `LightBudget`. The cell term is a multiplier on importance, like the existing sky-light daylight term, not a second budget.

No per-feature exception is needed.

## Failure modes and how each is caught

| Failure | Caught by |
|---|---|
| Portal not on a wall, door portal not at `DoorX`/`DoorZ`, slot outside its room, room outside the footprint | WorldChecks `interiors` invariant |
| A building with more than 255 content lines | Same check. Large buildings split into wings, each its own building blueprint with its own anchor |
| Interior detail creeping back into variant meshes | Check: no shell piece of a variant with a template lies inside a room box, except floors, hearths and stairs the template lists |
| Late cells, cells active, parts spawned per frame | Rule 15 counters, compiled out of play builds |
| Light flicker at doorways | Visibility weight goes through the crossfade. `GameCapture.LightBudget` gains a doorway view |

## Implementation cards

1. **`interior-freeze`**: add the variant-mesh check above with today's inn as the only allowed case. No new interior boxes from here on.
   - Touches: `ObjectChecks.cs`, `Buildings.cs`.
   - Verify: world tests for the objects area.
   - Depends on: nothing.
2. **`interior-template`**: `InteriorTemplate` for the inn, built from its layout (rooms, door and window portals, slots where `Interior()` puts things today), plus the `interiors` WorldChecks invariant. No output change.
   - Touches: `Structures.cs`, `Buildings.cs`, `WorldChecks.cs`, ground bake format.
   - Verify: world tests for structures and objects.
   - Depends on: nothing.
3. **`inn-contents`**: replace `Interior()` boxes with baked content lines over the template slots, drawn as instances.
   - GeneratorVersion bump. Inn interior shot from the same view before and after: the look may change slightly, nothing may go missing.
   - Touches: `Buildings.cs`, `GroundBake.cs`, `ObjectView.cs`.
   - Depends on: 2, and `lone-anchors` (the stable-ids follow-up in `scale-plan.md`, an anchor for the lone inn).
4. **`cell-activation`**: activation, prefetch, the window stand-in shader, the crossfade and counters.
   - Touches: new `Interiors` presenter, `ObjectInstances.cs`, a material in `content/materials.json`.
   - Verify: a walk-in capture with a frame-time trace (no frame over budget at the door), and a window view before and after activation.
   - Depends on: 3, and `area-grid` card 2 (static layer).
5. **`cell-lights`**: cell visibility term in `ScoreJob`, room openness read by `RoofSource`.
   - Touches: `Lights.cs`, `LightPresenter.cs`, `RoofSource.cs`.
   - Verify: `GameCapture.LightBudget` street view (indoor lights drop out of the street ranking) and a doorway view.
   - Depends on: 4.
6. **`house-interiors`**: templates and contents for houses and town buildings. Templates done (houses, town buildings, upper storeys, annexes, adobe walls, hermit huts and the hermitage); contents still to come.
   - Touches: `BuildingStyles.cs`, the kit walls.
   - Verify: GeneratorVersion bump, 1 seed shots.
   - Depends on: 5.

## Open questions for the owner

1. **Window stand-in look.** At distance, and until a cell loads, should windows show a fake parallax room, or stay a dark pane with a warm glow at night? Recommendation: the parallax room. It costs one shader, removes the empty-room problem, and reads well from the street.
