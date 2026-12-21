# Item store and ownership

Status: design (12-20). Nothing here is built.

## Goal and non-goals

- Goal: millions of placed items cost nothing until someone touches one. The host keeps a sparse record only for touched items, changes them through typed deltas, and tracks who owns them and whether they were stolen. Off-screen trade is counts, not items.
- Non-goals: an economy simulation, item crafting rules, or the save file format as a whole. This page defines the store's records and its one flat save block.

## Today

- `ObjectDeltas.cs` holds removals only: a `HashSet<ulong>` of removed ids binned per chunk, with `TryRemove` returning a `RemoveResult`. It is managed.
- `ObjectInteract.cs` sends removals as `ObjectDeltaRpc` (up to 60 ids). `InformJob` sends the whole removed list to each new connection. Fresh deltas go to every connection.
- `Households.cs` builds households with a home and an `Owned` list of object ids. It is managed and only checks read it.
- On the stable-ids branch, anchors and runtime ids exist, but runtime ids have no chunk, so the chunk-binned removal path cannot hold them.

## Data

Untouched items are not stored. Their def, position and baked owner come from the placed packs and interior contents (`interiors.md`). A record exists only after the first delta.

**`ItemRecord`**: host state, unmanaged, 32 bytes.

| Field | Bytes | Notes |
|---|---|---|
| id | 8 | scatter, anchor or runtime id (`stable-ids.md`) |
| def key | 2 | `objects.json` key, so a runtime item knows its def |
| count | 2 | stack size |
| flags | 2 | removed, moved, stolen, open, lit, broken, has-payload |
| version | 2 | increments on every delta. Wraps; only equality is compared |
| owner | 4 | 3-bit kind (none, household, town, player, faction) and a 29-bit index |
| area key | 2 | `area-grid.md`. Replaces the chunk, so runtime ids need no lookup |
| pad | 2 | |
| container | 8 | id of the holding container or inventory, 0 when loose |

**`ItemPlace`**: optional payload for moved and spawned items only (rule 16). Position is 12 bytes, yaw 2, pad 2: 16 bytes in all.

**`ItemDelta`**: 24 bytes, plus 16 for move and spawn. It holds id 8, the version it expects 2, type 1, flags 1, owner 4 and container 8. The types are remove, spawn, move, state, count, owner and contain.

**Stolen flag.** It lives on the stack (the record), not on each unit. A stolen stack never merges with a clean one, so a pocket can hold two stacks of the same def. Taking an owned item without paying sets the flag. Buying, or an owner giving the item, clears it.

**`HouseholdStock`**: off-screen trade, host state, sparse. It holds household index 4, clock time of the last settle 4, coin 4, and 8 goods counts of 2 bytes (food, drink, cloth, tools, wares and others from content): 28 bytes. The baked stock and the restock rate come from the household's job (`HouseholdJob`, `Households.cs`). Off-screen stock is closed-form from the shared clock (`DayNight.SharedClock`). A record exists only after a player trades with that household.

**Owners that stop existing.** Ownership passes up a fixed chain: household, then town, then none. A household ends when its last member is gone (`npc-schedules.md` deviation records). Its baked items and records then report the town as owner. The ownership is derived, so no records are rewritten. A stolen flag stays set but now names the town. A player owner never lapses: the record keeps the player's save id.

**Simultaneous grabs.** Every request carries the version it saw. The host applies requests in arrival order within a tick. The first request matching the version wins and bumps it. Later ones get a `Stale` reply (a new `RemoveResult` value) and the current record. Clients predict nothing for items. A grab shows only after the host reply, which keeps one authority.

**Rule 16 figures.** These are estimates. They assume 10,000 to 100,000 touched items per save, 30% of them moved or spawned, a hash map at half load, about 1,500 households at 2048, and up to 300 of them traded with.

| Item | Disk at 2048 | Memory | Occupancy | Per 4x side |
|---|---|---|---|---|
| Records | 0.4 to 3.7 MB in the save, nothing in the bake | 0.8 to 7.4 MB native | touched items only | x1. It grows with play, not with Size |
| Area index of records | none | 10 B per record, derived at load | same | x1 |
| Household stock | about 8 KB | about 8 KB native | traded households only | x1 |

## Flow

1. **Client request.** The client sends one request RPC with id, delta type, expected version and target, generalising `ObjectRemoveRpc`.
2. **Host check.** The host checks interaction reach (a physical range, rule 12 exempt), the def's interactive kind, the version and the owner rules. It applies the delta to the store and files it under the record's area key.
3. **Host send.** The reply goes to the requester. The delta goes to every connection whose interest set holds that key (`area-grid.md`). Each record changes at most once per tick, and deltas are sent in the tick they happen.
4. **Entering a cell.** A connection whose interest set gains a key gets the current records of that key, not their history. A busy market cell with 500 records is about 20 KB. It is spread over ticks within the per-frame budget.
5. **Client apply.** The client applies records over its baked view: it hides removed items, moves moved ones and spawns runtime ones on the shared instance path. Clients never write records.
6. **Off-screen trade.** No per-tick work. Stock settles closed-form only when a player trades with the household or opens its shop container.
7. **Save.** The host writes all records sorted by area key as one flat block, plus the stock records. At load it converts them once into native containers (rule 10).

## Shared systems reused

- Stable ids: every record is keyed by the one id. Def keys survive content edits. Runtime ids come from `RuntimeIds`.
- Area grid: the records' index and the delta routing are the area key. No second spatial map.
- Rule 11: deltas stay host-authoritative and work on any interactive def. Containers are ordinary interactive defs with a container trait.
- Shared clock: restock and owner lapse read `DayNight.SharedClock`, as herds do.

No per-feature exception is needed.

## Failure modes and how each is caught

| Failure | Caught by |
|---|---|
| Record whose def key was retired | Load check: `ObjectLibrary.DefOf` fails. The record is dropped and counted |
| Container cycle, or a container that does not exist | Store check on save and load (a WorldChecks-style invariant over the store) |
| Clean and stolen stacks merged | Same store check |
| Owner index out of range after a content change | Same store check. The owner falls to the next link in the chain |
| Stale grabs, records per cell, backlog bytes sent | Rule 15 counters. Store footprint reported (native bytes) |
| A record changing twice in one tick | Debug assert in the apply job, with a counter in play-test builds |

## Implementation cards

1. **`item-record`**: engine-free `ItemStore` in `Stabby.World` with the record, the typed deltas, version apply and the owner chain. `ObjectDeltas` becomes a thin wrapper with removal behaviour unchanged.
   - Touches: `ObjectDeltas.cs`, a new `ItemStore.cs`.
   - Verify: world tests for objects.
   - Depends on: the stable-ids branch.
2. **`item-area-sync`**: deltas filed by area key, a backlog on interest entry, and no more broadcast in `InformJob`.
   - Touches: `ObjectInteract.cs`.
   - Verify: the two-client netcode test from `area-grid.md`.
   - Depends on: 1, and area-grid cards 1 and 4.
3. **`item-take`**: move, contain and count deltas. Pick up, drop and put in a container. Player inventory is a container with a runtime id. `Stale` replies.
   - Touches: `ObjectInteract.cs`, input and inventory UI.
   - Verify: a netcode test with two clients grabbing one item in one tick (exactly one wins).
   - Depends on: 2.
4. **`item-owners`**: owners derived from baked households, the stolen flag and the owner chain.
   - Touches: `ItemStore.cs`, `Households.cs` reads.
   - Verify: world tests. A store check covers the chain.
   - Depends on: 3, and npc-schedules card 1 (households baked unmanaged).
5. **`household-stock`**: trade counts, closed-form restock and buying or selling that turns counts into records.
   - Touches: `ItemStore.cs`, `content/` job stock tables.
   - Verify: world tests over clock time (restock matches the closed form at any time).
   - Depends on: 4.
6. **`item-save`**: the flat save block and native load.
   - Touches: the host save path. None exists today, so this card adds the first one.
   - Verify: a round-trip test (save, load, equal store).
   - Depends on: 1.

## Open questions for the owner

1. **Theft from the dead.** When a household ends, should its goods be free to take, or still count as theft against the town? Recommendation: still the town's, so the stolen flag keeps working. Guards then have a reason to care about looted houses, and an ownerless rule can come later as a town trait.
2. **Grab feel.** Holding the pickup until the host replies costs one round trip (about 50 to 150 ms online). Recommendation: accept it for items. Combat keeps its own prediction.
