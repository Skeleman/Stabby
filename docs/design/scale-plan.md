# Scale plan: card order across the scale designs

Status: plan (12-20). This page orders the cards of `stable-ids.md`, `area-grid.md`, `item-store.md`, `npc-schedules.md`, `interiors.md`, `town-graph.md` and `city-occlusion.md`. Card names are the ones each doc uses.

## Stable-id cards

- **S0 `stable-ids`**: the existing branch (def keys, anchors, runtime ids). It merges first.
- **S1 `lone-anchors`**: follow-up. The lone inn, toll houses, bridges and mines get anchor ids instead of scatter ids.
- **S2 `district-keys`**: follow-up, optional. Districts keyed like defs, so reordering content does not move anchors.

## Dependency list

Each card can start once everything it names has merged. Cards in the same step can run in parallel unless the lanes below say otherwise.

| Step | Card | Needs |
|---|---|---|
| 0 | S0 `stable-ids`, `area-key`, `interior-freeze`, `interior-template`, `graph-lanes`, `occluder-bake` | nothing |
| 1 | S1 `lone-anchors` | S0 |
| 1 | `area-static` | `area-key`, S0 |
| 1 | `area-dynamic`, `view-points` | `area-key` |
| 1 | `item-record`, `npc-bake` | S0 |
| 1 | `graph-doors` | `graph-lanes`, S0 |
| 1 | `occluder-raster` | `occluder-bake` |
| 2 | `area-relevancy` | `area-dynamic`, `view-points` |
| 2 | `item-area-sync` | `item-record`, `area-key`, `view-points` |
| 2 | `item-save` | `item-record` |
| 2 | `inn-contents` | `interior-template`, S1 |
| 2 | `npc-schedule` | `npc-bake` |
| 2 | `graph-route` | `graph-doors` |
| 2 | `occluder-instances` | `occluder-raster` |
| 2 | `occluder-area` | `occluder-raster`, `area-static` |
| 3 | `cell-activation` | `inn-contents`, `area-static` |
| 3 | `item-take` | `item-area-sync` |
| 3 | `npc-wake` | `npc-schedule`, `area-relevancy` |
| 3 | `npc-routes` | `npc-schedule`, `graph-route` |
| 3 | `graph-portals` | `graph-route`, `interior-template` |
| 4 | `cell-lights` | `cell-activation` |
| 4 | `item-owners` | `item-take`, `npc-bake` |
| 4 | `npc-deviation` | `npc-wake`, `item-save` |
| 5 | `house-interiors` | `cell-lights` |
| 5 | `household-stock` | `item-owners` |
| any | S2 `district-keys` | S0 |

## Lanes

Cards that touch the same files run in one lane, in order. Lanes run in parallel.

- **Creatures lane** (`CreatureHost.cs`): `area-dynamic`, `view-points`, `area-relevancy`, `npc-wake`, `npc-routes`, `npc-deviation`.
- **Items lane** (`ObjectDeltas.cs`, `ObjectInteract.cs`): `item-record`, `item-save`, `item-area-sync`, `item-take`, `item-owners`, `household-stock`.
- **Interiors lane** (`Buildings.cs`, lights): `interior-freeze`, `interior-template`, `inn-contents`, `cell-activation`, `cell-lights`, `house-interiors`.
- **Town data lane** (towns and ground bake): `area-key`, `area-static`, `graph-lanes`, `graph-doors`, `npc-bake`, `npc-schedule`, `graph-route`, `graph-portals`.
- **Occlusion lane** (`ObjectInstances.cs`): `occluder-bake`, `occluder-raster`, `occluder-instances`, `occluder-area`.
- S1 and S2 go to whichever lane is free.

Ground bake format changes (`area-static`, `graph-lanes`, `npc-bake`, `inn-contents`, `occluder-bake`) each bump the GeneratorVersion. They merge one at a time, even across lanes.

## First milestone

The owner's cheap first step for interiors comes from step 0 and 2: `interior-freeze`, `interior-template`, then `inn-contents`. It needs only S0 and S1, so it can start right away beside the area grid work.
