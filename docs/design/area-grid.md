# Area grid: one spatial index for relevancy

Status: design (12-20). Nothing here is built.

## Goal and non-goals

- Goal: one fixed-metre grid that every system uses to find nearby things and to decide what each player hears about. That covers creatures, NPCs, items, buildings and deltas. It is the shared spatial index rule 16 names.
- Non-goals: replacing the terrain chunk stream (`WorldChunks`) or the per-chunk object store. Chunks stay the unit of baked placement. The grid is the unit of interest and lookup.

## Today

- `CreatureHost.cs` `CreatureHostSystem` builds a 16 m `NativeParallelMultiHashMap` each frame (`GridMeters`, `Cell` hash) for creature sensing only.
- The same system owns `GhostRelevancy`. It clears the set every frame and marks herds irrelevant by distance from each viewer to the herd's home. No other ghost kind can add to the set without being cleared.
- `ObjectInteract.cs` `InformJob` sends every removed id in the world to each new connection. `ObjectDeltas.InReach` scans 3x3 chunks.
- `EditGrid` (64 m) indexes feature edits at generation time. The 45 m zone grids are regional fields. Neither is a runtime index.
- Server-side reach still reads the camera in places. There is no per-connection view point.

## Data

The map is 23,040 m across at every Size. The cell is **90 m**: it divides the chunk at every Size (720 m at 2048, 180 m at 8192) and gives 256 x 256 cells. A key is 16 bits (x byte, z byte). The cell size is a fixed metre value. Rule 12 exempts it explicitly.

| Record | Fields | Bytes | Kind |
|---|---|---|---|
| `AreaKey` | x, z | 2 | derived from position |
| Static layer header | occupied keys (sorted, 2 B each), offsets (4 B each) | 6 per occupied cell | baked |
| Static layer entry | anchor id | 8 | baked: buildings, sites, gates, stalls |
| `AreaEntry` (dynamic) | entity index (4), kind (1), flags (1), sub-cell (1), pad (1), position x and z (8) | 16 | derived per frame |
| `AreaCell` component | key (2), sub-cell (1), pad (1) | 4 per ghost | derived; written by the job that moves the ghost |
| `Interest` buffer | one per connection: view point (12), reach (4), key list (up to 64 keys, 128) | 144 per connection | host, derived per frame |

Sub-cells: each 90 m cell splits into 6 x 6 sub-cells of 15 m. They replace the creature 16 m grid, so sensing and relevancy share one key.

**Rule 16 figures.** These are estimates. They assume about 2,500 anchored buildings and sites and about 1,800 occupied cells (a 1,000 m capital is about 130 cells, and 60 smaller settlements average about 25 cells each), plus up to 2,000 live dynamic entries near 8 players.

| Item | Disk at 2048 | Memory | Occupancy | Per 4x side |
|---|---|---|---|---|
| Static layer | about 31 KB (1,800 x 6 B + 2,500 x 8 B) | same, native | about 3% of cells, all real data, so sparse | x1. Area is fixed. If a 4x side ever meant 4x area, about x16 |
| Dynamic layer | none | about 32 KB native (2,000 x 16 B), rebuilt per frame | near players only | x1 |
| Interest | none | about 1.2 KB for 8 connections | per connection | x1 |

A dense 65,536-cell table would hold about 3% real data, so the static layer is a sorted sparse list (rule 16).

## Flow

1. **Bake.** The ground bake writes the static layer from town plans and anchored members (`Towns.cs` `TownPlan.Members`, `ObjectField.TownPlans`), sorted by key.
2. **Per frame on the host.** One Burst job rebuilds the dynamic layer from every ghost that moves (creatures, NPCs, players, loose items) and writes each ghost's `AreaCell`. Movers write their own position. The grid job only reads it.
3. **Interest on the host.** For each connection, a view point comes from its player entity, never the camera. Reach is the largest `Detail.SimulationReach` among the kinds in play at the fixed reference FOV. The job writes the disc of keys within reach plus one ring of margin into `Interest`. A key leaves the set only after the player is a full cell outside the margin, which gives hysteresis.
4. **Relevancy on the host.** A single `AreaRelevancySystem` owns `GhostRelevancy`. A ghost is irrelevant to a connection when its `AreaCell` key is not in that connection's interest set. Creature code stops touching the relevancy set.
5. **Deltas.** Deltas are filed under the key of the thing they change. When a key enters a connection's interest set, the host sends that cell's backlog. After that, fresh deltas go only to connections whose set holds the key (`item-store.md`).
6. **Clients.** Clients build the same dynamic layer from their own ghosts for local queries: interaction picking, interior activation and NPC presentation. Nothing about the grid itself crosses the network.

## Shared systems reused

- Rule 13: the brain job's neighbour grid becomes the sub-cell level of this grid. Herds beyond reach stay plan data. Waking is interest-driven, through the existing crossfade.
- Rule 12: reach is screen-size derived at the fixed reference FOV. Only the cell size is in metres, as the rule allows.
- Rule 16: this is the one index. Interiors, the item store, NPC records and the town graph all find their records through `AreaKey`.
- Stable ids: static entries are anchor ids, so they survive regeneration.

No per-feature exception is needed. The relevancy change removes one: today creatures are the only ghosts with interest management.

## Failure modes and how each is caught

| Failure | Caught by |
|---|---|
| Static entry filed under the wrong key | WorldChecks `area index` invariant: every anchor sits in the cell of its position |
| Ghost with a stale `AreaCell` | Debug counter: ghosts whose position is outside their cell by more than a sub-cell |
| Interest key list full (64) | Rule 15 hit counter. The cap is raised only with a measured reason |
| A second writer to `GhostRelevancy` | Lint: only `AreaRelevancySystem` may take it read-write (`lint-allow.txt` stays empty for it) |
| Backlog sent twice, or never sent, on entering a cell | Netcode test: two clients far apart each receive only their own cells' deltas |

## Implementation cards

1. **`area-key`**: engine-free `AreaGrid` in `Stabby.World` (key, sub-cell, disc enumeration with margin). Unit tests only.
   - Touches: new `AreaGrid.cs`.
   - Verify: world tests for the core area.
   - Depends on: nothing.
2. **`area-static`**: bake the static layer from town anchors, plus the `area index` invariant.
   - Touches: `GroundBake.cs`, `WorldChecks.cs`.
   - Verify: world tests for objects and towns. Footprint reported.
   - Depends on: 1, and the stable-ids branch (anchors).
3. **`area-dynamic`**: the dynamic layer as one singleton built per frame. The creature brain reads it instead of its own 16 m map, with sensing radius unchanged.
   - Touches: `CreatureHost.cs`, a new `AreaDynamicSystem`.
   - Verify: creature tests and the creatures bench (no frame-time regression, same herd behaviour on the fixed seed).
   - Depends on: 1.
4. **`view-points`**: per-connection view points from player entities, plus the `Interest` buffer. Server reach code stops reading the camera.
   - Touches: `CreatureHost.cs` `GatherViewers`, the netcode bootstrap.
   - Verify: netcode tests for host plus two clients.
   - Depends on: 1.
5. **`area-relevancy`**: `AreaRelevancySystem` as the single owner of `GhostRelevancy`, `AreaCell` on every ghost, the lint above.
   - Touches: `CreatureHost.cs` (remove `ClearRelevancy` and `Relevancy`), a new system, `tools/Stabby.Lint`.
   - Verify: the two-client test from the failure table.
   - Depends on: 3, 4.

## Open questions for the owner

None. The cell size (90 m) is a technical choice. It divides every chunk size and keeps keys at 16 bits.
