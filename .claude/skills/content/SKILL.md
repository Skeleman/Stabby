---
name: content
description: Add or change Stabby authored content (content/*.json such as biomes.json, sketch.json and their schemas). Use whenever a JSON file in content/ or its loader in Stabby.Content changes.
---

# Changing content

Content is data the generator reads, never code. Only `src/Stabby.Content`
opens files; `Stabby.World` receives typed objects.

Every change touches four places in one go:

1. **Data** - `content/<name>.json`. Keep `schemaVersion` at the top.
2. **Schema** - `content/schemas/<name>.schema.json`. Add every new field with
   type, range and `required`; keep `additionalProperties: false`. Bump the
   schema's version and the loader constant (e.g. `BiomeSchemaVersion`) when a
   field is renamed, removed or changes meaning.
3. **Loader** - `Stabby.Content` (`ContentLoader`, `SketchFile`). Map JSON to
   World types and reject bad data with a clear `InvalidDataException`
   naming the file and field. Range and cross-reference rules live in a World
   `Validate` method (e.g. `Biomes.Validate`) so Unity gets them too.
4. **Test** - extend the schema test (`BiomeContentMatchesSchema` pattern):
   every property in the data is allowed by the schema, required fields exist,
   counts match (`BiomeContentLoads`). New file = new schema test.

## Object keys

Every object def in `content/objects.json` has a numeric `key`. A new def takes
one above the largest current or retired key. Never change or reuse a key; when
a def is removed, add its key to `retiredKeys`. See `docs/design/stable-ids.md`.

## Adding a town type

A town type is one entry in `towns` of `content/objects.json`; no code change
is needed while it uses the existing roles and places.

- Top level: `id`, `tier` (hamlet, village, town, city), `biomes`, siting
  (`seekM`, `reliefM`, `waterM`), and `quality` plus `share` when it should
  win sites from smaller tiers.
- `streets`: lane length and width, side lane count, layouts, lane light.
- `plots`: setback, yard, gap, slot and jitter spacing of lane plots.
- `wall` (optional): ring object, gate width, gap and outward margin.
- `districts`: exactly one `market` (plaza, square, pieces at `centre`,
  `square` or `plaza`), any `residential` (pieces at `lane`), at most one
  `farm` (fence object, field count and size). A piece is an object id, a
  place and a `[min, max]` count; pieces are placed in listed order.

`ObjectLibrary.Validate` names the town and the fault. A new role or place is
a code change in `TownDistrict` and `Towns`. New or edited towns alter
generated worlds.

If the change alters generated worlds, follow the worldgen skill (version
bump, sweeps, sheet).

`sketch.json` round-trips: `gen` writes it, `--sketch` reads it back, and
`TestWorldsTests.CachedWorldsMatchFresh` must still pass. Keep new sketch fields
optional with defaults so older files still load.
