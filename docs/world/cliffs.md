# Cliffs

One rule turns any steep, high wall of the world into a cliff face. Design
note for card b/cliff-geometry; status per section.

## Today (GeneratorVersion 249)

| Landform | Wall comes from | Limit |
|---|---|---|
| Canyon, river gorge, mountain scarp | heightfield slope + `NearField.Crag` detail | one height per column: no vertical face, no overhang; crag amplitude capped at `CragMaxM` 10 m; reads as stretched noise |
| Mesa | heightfield `Mesas.Raise/Profile` + `Mesas.Lip` carve edits | wall is a steep ramp; only the lip is real 3D |
| Butte, sea stack | own edit shapes (`FeatureEdit.Mesa`, `Stack`): lobed rim, flutes, strata grooves, talus | good faces, but private to the shape |
| Slot canyon | `SlotCanyon` carve edit | own wall profile |
| Coast | shore profile in the sample function | no sea cliff |
| Any steep tile | `Features.Undercut` / `Overhang` capsule carves | isolated notches, not a face |

Why it keeps failing: every landform invents its own wall, and the common
case (heightfield + crag) cannot hold a vertical face. Instanced slabs
(b/pt-canyonkit, dropped) were a second geometry system pasted over it.

Punchy reference: cliffs were a landmark shape stamped into the heightfield
facing downhill, strata coloured by world height, rock kept on far LODs by
slope from the fine data. The strata-by-height and far rock carry over;
the heightfield-only face is the part to leave behind.

## The rule

A cliff is a solid-field edit, shape `Cliff` (id 21), meshed by the existing
`SurfaceNets.Edited` path. No new mesher, no second geometry system.

**Siting** (`Cliffs.Place`, stream `"cliffs"`, after landforms and
hydrology): scan the heightfield per tile (as `Features.Undercut` does) for
wall runs: slope above a threshold, relief above a minimum, rock exposed.
Follow each run along its contour and emit one edit per segment, storing:
foot line (A-B), rim height, face height, outward normal, regional strata
offset, hardness class, source tag (canyon, mesa, coast, gorge, scarp),
seed. Inputs are only the land itself; landforms never call it per feature,
they just make walls and the rule finds them.

**Field** (`FeatureEdit.Cliff`, pure function of position): inside the
bounds, replace the ramp with a face at horizontal offset
`o(s, y)` from the foot line, `s` along strike, `y` world height:

- base: near-vertical, batter by hardness (hard rock steeper);
- buttresses and gullies: low-frequency noise in `s`, slowly varying in `y`,
  warped so spacing never repeats;
- ledges and benches: steps in `y` at strata boundaries from the one
  material library (world height + regional offset), deeper under soft beds;
- undercuts and overhangs: hard bed over soft bed lets `o` go negative;
- rim: sharp, kept by the mesher's QEF pass (`Covers`);
- foot: blends into the heightfield talus slope over a short band;
- ends: amplitude tapers to zero so segments and plain ground meet cleanly.

Applied as add above the mid-slope line and carve below it, both from the
same `o`, so the edit never grows the wall's footprint beyond its bounds
and neighbouring segments agree where they overlap.

**Debris**: fallen blocks, talus boulders and free pillars are objects from
`content/objects.json` placed by the normal object stage reading the cliff
edits (rule 11). Nothing instanced is ever part of the face.

## Consumers

- Canyon, gorge, scarp, mesa wall, coast: no code of their own; the scan
  finds their walls. `Crag` stays for slopes below the cliff threshold and
  fades out inside cliff bounds. Butte and sea stack keep their shapes
  first, then move their face function onto the shared one.
- Roads and trails: cliff bounds raise path cost; a deliberate cut is a
  carve edit ordered after the cliff.
- Towns: siting reads cliff edits for rim setbacks; later retaining walls
  and walkway cuts are ordered edits on the same field.
- Water: a river crossing a rim is a fall; hydrology already owns the drop,
  the cliff only shapes the face behind it.
- Material: rock by library index from strata height, coats on upward
  faces (ledges take the biome coat). No vertex colour.
- Contact darkening: debris objects stamp as any object does.
- Collision: the same sample function; nothing extra.

## Far view

Same field at every ring. An edit thinner than 0.75 step is dropped by
`MeshedIn`, so the cliff edit reports its full wall thickness (face height
x batter), not its relief, and coarse rings keep the vertical silhouette
while buttress and ledge terms fade by step size inside the field. Ring
choice stays screen-size driven (rule 12); no metres in the rule.

## Cost

Chunks a cliff edit touches leave the heightfield fast path for the general
mesher; that is the cost. Bound it by siting only real walls (relief and
slope thresholds), tight per-segment bounds, and lookup through `EditGrid`.
The slice reports, from counts: cliff edits per world, chunks moved off the
fast path, triangles per touched chunk before and after.

## Architecture check

Engine-free; one representation (edits in the one solid field); own stream;
invariants in `WorldChecks` (face inside bounds, segments continuous, no
edit on water or under a town); version bump to 250; world file stores
edits as it does today.

## Open risks

- Coarse-ring silhouette if the wall is thinner than a far step.
- General-mesher share of chunks in canyon country.
- Overlap order with cave mouths, mesa lips and undercuts.

## Slices

1. Rule + field + checks on mesa walls (best existing walls, already carry
   lip edits). Planned.
2. Canyon and gorge walls, crag fade. Planned.
3. Coast, debris objects, butte/stack onto the shared face. Planned.
