# Stable object ids

Status: lane b/stable-ids (12-20). The ids are unique by construction. No id is
ever a hash.

## Why

Today an id is `chunk << 40 | def list index (8 bits) << 32 | placement ordinal`.
Reordering `content/objects.json` or adding a def moves every id after it.
Changing a generator moves the ordinals. A saved removal, an owner record or a
quest target would then point at another object. The 8-bit def field also caps
the game at 256 object kinds.

## 1. Id spaces

The top two bits choose the space, so ids from two spaces can never be equal.

| bits 63-62 | space | holds |
|---|---|---|
| `00` | scatter | wild objects nobody owns: grass-like, pebbles, rocks, road and cave dressing |
| `01` | anchor | authored town things that ownership, quests and saves refer to |
| `1x` | runtime | things created during play, from a host counter |

### Scatter: `chunk 16 | key 14 | ordinal 32`

- chunk: `ChunksAcross^2`. An object tile is 64 cells up to 2048 and 720 m from there on
  (`WorldConfig.ObjectTile`), so the count is 1024 at 2048, 4096 and 8192 and 16 bits leave 64x room.
  The grid sync chunk (`WorldChunks.Size`) stays 64 x 64 cells at every size.
- An id is stable for one generator version and one map size. Another size has other land, so
  other ordinals; from 2048 up the tiles themselves are the same 720 m squares.
- key: the def key from `objects.json` (section 2), capped at 16383.
- ordinal: per (chunk, def), in placement order. Fine tiles add `sub << 20`, and sub runs up to subs^2 (4096).
  - The largest measured low 20 bits is 90,433 (seed 13 at 256, where a tile is 64 cells x 90 m = 5.76 km; from 2048 up it is 720 m).
  - The ordinal feeds placement draws, so it keeps all 32 bits of the old layout; that is why chunk and key are narrower than first planned.
- `ObjectIds.Make` throws if chunk or key overflows.

### Anchor: `town 10 | district 5 | plot 11 | key 14 | item 12 | slot 8`, 2 bits spare

| level | source | measured max (seeds 3 and 13; sizes 256, 512, 2048) | bits (cap) |
|---|---|---|---|
| town | `TownPlan.Landmark` (sketch landmark index) | 3 (4 towns) | 10 (1022; 1023 is lone) |
| district | `MemberDistricts[i]`, an index into `TownDef.Districts`; 31 means none | 5 district defs | 5 (30 + none) |
| plot | ordinal of the plot among this plan's plots of the same district; 2047 means none | 60 plots in one district, 68 in one town | 11 (2046 + none) |
| key | the def key | 125 defs | 14 (16383) |
| item | ordinal among the plan's objects with the same (district, plot, key), Members then Works | 73 loose objects per (district, key); 9 of one def on one plot | 12 (4095) |
| slot | 0 for now; 1-255 are kept for slots inside blueprints such as interiors and stalls | 0 | 8 |

The Novigrad target is about 1000 buildings in a capital. If they spread over
about 10 districts, that is about 100 plots per district, which is 20x under
the plot cap.

Lone anchors are objects that belong to a site but to no town: bridges, toll
houses and their barrier poles, the lone inn and the mine kit. They use town
1023, district none and slot 0. The plot field holds the site and item counts
pieces within it:

| kind | site | item |
|---|---|---|
| bridge | ordinal of the valid bridge segment in road order | piece along the span |
| toll house, barrier pole | toll ordinal (a pair shares it; keys differ) | 0 |
| lone inn | ordinal among that def's discoveries | 0 |
| mine kit (timber, rail, cart) | mine, numbered by first tile in carve order | candidate spot along that mine's edges, counted before chance and fault filters |

Each tuple is unique by construction, so ids never collide and never hash.
Overflow leaves a scatter id, which the check fails.

Plots get their own anchor: `key 0, item 0, slot 0`. Def keys start at 1, so a
plot anchor can never equal an object anchor.

### Runtime: `1 | counter 63`

`RuntimeIds` hands out `RuntimeBit | n` with n from 1 upward. The host owns the
one counter and saves `Next` with the world. This lane reserves only the bit and
the type. No gameplay uses it yet.

## 2. Def keys

- Every def in `content/objects.json` has `"key": n` (1-16383).
  - A key is assigned once and never reused.
  - Renaming or reordering a def keeps its key.
  - A new def takes the next free key: one above the larger of the current maximum and the retired maximum.
- `"retiredKeys": [...]` at the top of the file lists keys of removed defs. They stay reserved forever.
- `ContentLoader` and `ObjectLibrary.Validate` fail when a key is:
  - missing or out of range;
  - a duplicate;
  - retired;
  - the same as an entry in `retiredKeys` listed twice.
- At runtime, def lookups stay list indexes.
  - `ObjectLibrary.DefOf(id)` maps an id's key to the current index.
  - It returns -1 for a key the library no longer has.

## 3. Baked packs (PlacedPack)

- Each packed chunk starts its def column with a per-pack table: `varint count`, then `varint key` for each local index.
- The def column then stores the local index:
  - 1 byte when a chunk has 256 keys or fewer;
  - 2 bytes (low column, then high column) above that.
- Unpack maps each key to the current library index.
  - An unknown key makes the pack invalid, and the chunk is regenerated. A pack never reads a wrong def.
- A home id (scatter, this chunk, the object's own key) still packs as `ordinal << 1`.
  - Anchors are not home, so they pack as 8 raw bytes.
  - There are about 100-230 anchors per world.

## 4. Data growth (rule 16)

| item | per world at 2048 (seed 3) | occupancy | per 4x side |
|---|---|---|---|
| key table in placed packs | 7.9 KB before compression | 1 per chunk and fine tile | O(packs): about x16, while objects also grow about x16 |
| anchor ids in packs | 8 bytes per town object (about 90 objects), under 1 KB | towns only | about x1 (towns scale with landmarks) |
| def column | unchanged, 1 byte per object | every object | O(objects) |
| `ObjectDef.Key`, key-to-index map | about 1 KB | per library | x1 |
| `ObjectInstance.Id` | unchanged, 8 bytes | every object | O(objects) |

Measured (seed 3, ground bake): at 2048 the 1024 chunk packs hold 7,910 table bytes before compression (about 7.7 per pack, 0.03% of 25.2 MB raw and 19.3 MB packed). At 512 the 64 packs hold 1,322 bytes, so one 4x side step grew it x6.0. Memory: the table lives only inside the packed bytes; unpacking keeps a transient key-to-index array per chunk. No native or GPU data changes.

## 5. Where anchors are assigned and what still moves them

- `ObjectField.TownPlans()` assigns anchors once per plan, after `TownGardens` and before chunk binning.
  - The ground bake stores Members and Works with their ids, so a loaded bake keeps them.
  - `EmitTown` reads the member's anchor. It still advances the chunk ordinal, so the scatter ids around it do not change.
  - If any level overflows, the member keeps a scatter id. The WorldChecks invariant then fails the world.
- WorldChecks `anchors` recomputes every town path and every lone anchor and fails when:
  - a level overflows its bits;
  - a stored id differs from its recomputed path;
  - two anchors are equal;
  - a lone anchor names a district or slot, or decodes to another def;
  - an anchor resolves to a chunk other than the one that emits it.
- WorldChecks `object ids` also fails a lone-kind object that holds no lone anchor.
- What still moves an anchor today. None of these causes a collision; they move ids within the anchor space.
  - town: the sketch's landmark list. A sketch generator change can renumber the landmarks.
  - district: the order of `districts` in that town def. Reordering it in content moves the district field. Keying districts like defs would fix this.
  - plot and item: this town's own layout order (`PlanTown`, `TownDistricts`, `TownWorks`, `TownGardens`).
    - They are stable against changes to unrelated defs and other content.
    - They are not stable against a change in this town's layout rules.
    - `PlanTown` also sees the plans sited before it (`used` tiers, overlap), so a change that re-tiers an earlier town can re-plan this one.
  - A member's plot is found by geometry (the pad under it), not carried from the blueprint step. Plans do not yet keep an explicit building-to-plot link.
- Still scatter ids, not yet anchors: discoveries other than the lone inn, and field crops (owners hold the plot, not each plant). They move with their chunk's placement order, as before.
- Lone anchors move only when their own site order changes: road order for bridges and tolls, discovery order for the lone inn, carve order for mines.

## 6. Generator version, deltas and host sync

- `GeneratorVersion` is 459 (lone anchors; 454 brought town anchors). Ids are part of the placed packs and the ground bake, so old bakes are rebuilt. Placement output (defs, positions, sizes) does not change.
- `ObjectDeltas` still keys removals by id, binned per chunk:
  - Scatter ids carry their chunk.
  - For anchors, `ObjectField.ChunkOf(id)` looks the chunk up in an anchor-to-chunk map built from the town bins.
  - Runtime ids have no chunk yet (-1).
  - `Apply(id)` accepts scatter ids only. `Apply(id, chunk)` takes the resolved chunk, and `TryRemove` uses it.
  - Once an anchor or runtime object is interactive, the remove message must carry the chunk too.
- Host sync sends the same 64-bit id, so the message size does not change.
- Today only loose stones and brushwood are interactive. Both are scatter, so their removal path works as before.
