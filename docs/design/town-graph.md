# Town graph for pathfinding

Status: design (12-20). Nothing here is built.

## Goal and non-goals

- Goal: one baked graph per town of lanes, roads, gates, doors and interior portals. Awake NPCs and mounts find routes through it cheaply on the host, and schedules get a travel-time factor from it.
- Non-goals: a navmesh, wilderness pathfinding for herds (they keep `HerdRoute` and the brain's local steering), and moving obstacles (the brain's local avoidance handles those).

## Today

- `Towns.cs` `TownPlan` already holds lane segments (`Lanes`, in groups of four floats), lane `Nodes`, the plaza, wall radius and gate width. `GateGap` puts gates on the main axis.
- `Roads.cs` `RoadSegment` (dirt, ford, lane, tunnel, bridge) links sites across the map. `ObjectField.Roads()` builds them.
- `Structures.Door(shape, key)` gives each building variant's door point, and `StructureLayout` keeps `DoorX`/`DoorZ`.
- No agent walks a town. Creature plan ground checks `Blocked` and `Crosses` for herds.
- Settlement docs plan a gate wherever a road or spine crosses the wall. Today the ring wall has one gap.

## Data

**`TownNode`**: baked, 16 bytes. It holds x and z (8), height as a half (2), kind (1: lane, road end, gate, door, portal, room), flags (1: wall gap, stair, indoor) and an anchor index (4, the building or gate it belongs to, or none).

**`TownEdge`**: baked, 8 bytes. It holds the target node (2, local to the town), length in decimetres (2), kind (1: lane, road, door, stair, gate, portal), width class (1) and a cost class (2: open, closed at night, owner only).

**Town blob**: per town, holding nodes, an edge offset per node (4 bytes) and edges, plus a **detour factor** (2 bytes): the mean route length over straight distance between sampled door pairs. Schedules use it for travel time without a search (`npc-schedules.md`).

**World links**: no new record. A road segment end within a town's radius links to that town's nearest gate node, derived at load from `RoadSegment`.

**No footprint bitmask.** Whether a point lies inside a building can be answered from the area grid static layer and each variant's layout bounds. It can be derived on demand, so rule 16 does not allow storing it.

**Route cache**: host only. It keeps up to 256 routes keyed by start and end node, as node lists, in a native buffer of about 64 KB.

**Rule 16 figures.** These are estimates. They assume a capital of about 1,000 buildings gives about 2,000 lane and gate nodes, 1,000 door nodes and 4,000 room and portal nodes once interiors exist (7,000 nodes, 2.5 edges each). About 60 smaller settlements average 700 nodes.

| Item | Disk at 2048 | Memory | Occupancy | Per 4x side |
|---|---|---|---|---|
| Capital blob | about 270 KB (7,000 x 16 + 17,500 x 8 + offsets) | same, native | town area only | x1 |
| All towns | about 2.9 MB | same | towns only, about 3% of area cells | x1. Map area is fixed. If a 4x side ever meant 4x area, about x16 |
| Route cache | none | about 64 KB, host only | awake agents | x1 |

Before interiors exist, rooms and portals drop out and the total is about 1.2 MB.

## Flow

1. **Bake (gen time only).** After town plans and anchors:
   - lane nodes and edges come from `Lanes` and `Nodes`;
   - gate nodes go at each wall gap;
   - door nodes come from each anchored member's `Structures.Door` point, joined to the nearest lane by a short edge;
   - road ends join gates;
   - interior templates (`interiors.md`) add room nodes and portal edges, so a door node leads indoors.

   The bake then samples the detour factor and writes the blob into the ground bake. It runs once per world and needs no stored intermediate.
2. **Queries (host).** An awake agent's want gives a target anchor (`npc-schedules.md`). The brain asks for a route from its nearest node. A Burst A* job answers queued requests within a per-frame node budget. Results go to the cache. Agents follow node lists and steer locally.
3. **Clients.** Clients load the same blob only for presentation, such as lantern routes or debug views. They never path-find. NPC positions arrive as ghosts.
4. **Network.** Nothing crosses the network. Route results stay on the host. Cost classes that change with time (gates closed at night) are read from the shared clock, not sent.

## Shared systems reused

- Rule 13: route requests come from the one brain job and are answered by one shared job under the shared frame budget. There is no per-agent search.
- Rule 11 blueprints: door and portal points come from the kit layouts that build the buildings, so geometry and graph cannot disagree.
- Area grid: the nearest node is found through the static layer, and the start of a search is bounded to the area keys around it.
- Stable ids: nodes refer to anchors, so schedules and interiors name places by id.

No per-feature exception is needed.

## Failure modes and how each is caught

| Failure | Caught by |
|---|---|
| A door, gate or place not reachable from the town's main gate | WorldChecks `town graph` invariant: one connected component per town |
| An edge passing through a building | Same invariant, testing edges against layout bounds |
| A door node away from its layout's door point | Same invariant |
| Searches cut off by the node budget, cache misses, queue length | Rule 15 counters |
| A detour factor outside 1.0 to 3.0 | Invariant. A higher value means the lanes are broken |

## Implementation cards

1. **`graph-lanes`**: lane, gate and road-end nodes and edges, the town blob in the ground bake, and the connectivity invariant.
   - Touches: `Towns.cs`, `GroundBake.cs`, `WorldChecks.cs`.
   - Verify: world tests for towns. Footprint reported.
   - Depends on: nothing.
2. **`graph-doors`**: door nodes for anchored buildings, the door and edge invariants, and the detour factor.
   - Touches: `Structures.cs` reads, the graph builder.
   - Verify: world tests for towns.
   - Depends on: 1, and the stable-ids branch.
3. **`graph-route`**: Burst A* job with a node budget, the route cache, a query API for the brain job, and counters.
   - Touches: a new `TownRouteSystem`, `CreatureHost.cs` wants.
   - Verify: a unit test on a baked town (the route length matches the reference search), plus the creatures bench.
   - Depends on: 2.
4. **`graph-portals`**: room nodes and portal edges from interior templates.
   - Touches: the graph builder.
   - Verify: world tests (every room reachable from its door).
   - Depends on: 3, and interiors card 2.

## Open questions for the owner

1. **Herds in towns.** Should wild herds stay out of towns (town radius as ground they avoid), or wander in through the graph? Recommendation: they stay out. Livestock and mounts that belong to a town are people-side agents and use the graph.
