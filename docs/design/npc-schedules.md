# NPC schedules from the shared clock

Status: design (12-20). Nothing here is built.

## Goal and non-goals

- Goal: tens of thousands of townsfolk who keep a day plan without costing anything off-screen. Where an NPC is follows from the shared clock and a baked record. Only NPCs whose story has changed (killed, fled, hired, angered) get a host record. Near players they wake into the creature brain job.
- Non-goals: dialogue, quests and faction politics. This page gives them a stable person, a place and a time to hook into.

## Today

- `Households.cs` builds households (members with age, family, partner, given name, `HouseholdJob`, and a `Home` anchor) from `TownPlans()` with their own streams. They are managed and only checks read them. Nothing walks.
- `CreatureHerd.cs` `HerdRoute.At(t)` gives a herd's position in closed form from the clock: four points, smoothstep legs, a phase. This is the model to follow.
- `CreatureHost.cs` runs one Burst brain job for every species with staggered thinking. `CreatureState` and `CreatureBrain` are the near-state components.
- The clock is `DayNight.SharedClock()`, the server tick time. `SkyDef.Hour` turns it into a time of day.

## Data

**`NpcRecord`**: baked, one per household member, 32 bytes, unmanaged.

| Field | Bytes |
|---|---|
| home anchor | 8 |
| work anchor (0 when the job is home-based) | 8 |
| household index | 4 |
| look seed (body, clothes) | 4 |
| schedule template | 2 |
| given name index | 2 |
| family name index | 2 |
| job (`HouseholdJob`) | 1 |
| age band | 1 |

The NPC id is its index in this table, which is sorted by town, household and member. That keeps it stable for as long as household generation is. Changes to household rules bump the GeneratorVersion, as any output change does.

**`ScheduleEntry`**: authored content. It holds a start in quarter hours (1 byte), a place kind (home, work, market, inn, temple, plaza, gate, field), an activity (sleep, work, eat, trade, idle, patrol) and a slot role (bed, bar, stall, bench), each 1 byte: 4 bytes per entry. About 20 templates of 6 to 10 entries is under 1 KB. Each NPC shifts its entries by up to 30 minutes from its seed (`Rng.Mix`), so a street does not empty at once.

**`TownPlaces`**: baked, per town. It lists the anchors of each shared place kind (plazas, inns, markets, temples, gates): about 30 x 8 bytes per town. An NPC uses the place of its kind nearest its home, found at bake.

**`NpcDeviation`**: host state, sparse, 32 bytes. It holds NPC id 4, flags 2 (dead, fled, hostile, hired, follows, rehoused), override anchor 8, until (clock time) 4, last position 12 and health 2. Deviations with an `until` lapse back to the schedule when it passes. Death and rehousing never lapse.

**Live NPCs**: `CreatureState` plus `CreatureBrain`, the creature components as they are, with an `NpcLink` (id 4 bytes) so the brain can ask the schedule for its want.

**Rule 16 figures.** These are estimates. They assume about 20,000 NPCs at 2048 (the 15,000 to 30,000 target), up to 2,000 deviations in a long save, and up to 800 awake near a capital.

| Item | Disk at 2048 | Memory | Occupancy | Per 4x side |
|---|---|---|---|---|
| NPC records | about 640 KB in the bake | about 640 KB native | every NPC | x1. They grow with towns, not with Size |
| Town places | about 15 KB | same | every town | x1 |
| Deviations | about 64 KB in the save | about 64 KB native | deviating NPCs only | x1 |
| Awake NPCs | none | about 120 KB (800 x about 150 bytes) | near players | x1 |

## Flow

1. **Asleep, on host and client.** `Schedule.At(record, clock)` is engine-free and closed-form. It returns the current entry, its place anchor and, between entries, the travel leg. Leg timing is the straight distance times the town's baked detour factor (`town-graph.md`) at the NPC's walk speed, so asleep NPCs need no path search. Nothing runs per tick. Anything that needs to know where an NPC is calls the function. Interiors use it to place sleepers and barkeeps, and shops use it to know whether they are open.
2. **Waking (host).** An NPC wakes when its current position (from step 1, or its deviation) lies in an area key that some connection's interest set holds (`area-grid.md`). The host spawns it as a brain-job body within the per-frame budget, at the schedule position, and fades it in through the shared crossfade on clients.
3. **Awake.** The brain job drives it like any creature. Its want is the schedule target: walk the route, go to the slot, do the activity. Senses and reactions (fear, anger) are the brain's own.
4. **Sleeping again (host).** When its key leaves every interest set, the host compares the NPC with its schedule. If the NPC is where its schedule puts it, give or take one sub-cell, it is dropped with no record. Otherwise a deviation is written, with `until` set by the cause.
5. **Network.** Awake NPCs are ghosts with the creature ghost fields, made relevant by area key. Asleep NPCs send nothing. Clients compute the same schedule from the same clock for far presentation, such as lit windows or how busy a market is.
6. **Save.** Deviations are written as one flat block next to the item store (`item-store.md`).

## Shared systems reused

- Rule 13: NPCs are species in creature content (a people body set) running in the one brain job, with one presentation path. Proposal for the owner's review: widen rule 13's wording from creatures to "creatures and people", so NPCs are covered by the rule rather than an exception to it.
- Shared clock: `DayNight.SharedClock`, as herds use. The schedule is the people form of `HerdRoute.At`.
- Rule 12: waking follows interest, which is screen-size reach at the fixed FOV. Fading in uses the shared crossfade.
- Area grid: waking and relevancy use area keys. Item store: owner lapses read deviation death flags. Stable ids: homes, workplaces and places are anchors.

## Failure modes and how each is caught

| Failure | Caught by |
|---|---|
| A template entry with no place in a town (no inn in a hamlet) | WorldChecks `npc schedules` invariant: every entry of every NPC resolves to an anchor, and templates name fallbacks (inn, else plaza, else home) |
| A place unreachable from home in the town graph | Same invariant, using `town-graph.md` routes |
| Two NPCs on one bed or stall slot at the same hour | Same invariant, over each NPC's day |
| Wake spikes when a player enters a market | Rule 15 counter: wakes deferred by the frame budget |
| An NPC away from its schedule without a deviation | Counter in the sleep step, rule 15 |
| Deviations growing without bound | Footprint report. Lapsed records are pruned at save |

## Implementation cards

1. **`npc-bake`**: households, `NpcRecord` and `TownPlaces` baked unmanaged into the ground bake. Checks read the baked form.
   - Touches: `Households.cs`, `GroundBake.cs`.
   - Verify: world tests for towns. Footprint reported.
   - Depends on: the stable-ids branch.
2. **`npc-schedule`**: schedule templates in content with loader validation, engine-free `Schedule.At`, and the `npc schedules` invariant. Travel legs are straight lines until card 4.
   - Touches: `content/`, `Stabby.Content`, a new `Schedule.cs`, `WorldChecks.cs`.
   - Verify: world tests over a full day for one town.
   - Depends on: 1.
3. **`npc-wake`**: a people body set in creature content, waking and sleeping by interest, schedule targets as wants.
   - Touches: `CreatureHost.cs`, `CreatureData.cs`, `content/` creature defs.
   - Verify: the creatures bench with a market full of NPCs (no frame over budget), and an in-game capture at the inn at two hours.
   - Depends on: 2, and area-grid card 5.
4. **`npc-routes`**: awake NPCs walk town-graph routes and scale their pace to arrive on schedule.
   - Touches: `Schedule.cs`, `CreatureHost.cs` wants.
   - Verify: world tests (awake NPCs walk the route and arrive within one quarter hour of the schedule).
   - Depends on: 2, and town-graph card 3.
5. **`npc-deviation`**: deviation records, lapse and the save block.
   - Touches: `CreatureHost.cs`, the host save path.
   - Verify: a netcode test (anger an NPC, leave, return: it is still hostile; after `until` it is back on schedule).
   - Depends on: 3, and item-store card 6 (save path).

## Open questions for the owner

1. **Replacing the dead.** Do towns refill households and jobs whose people died? Recommendation: not at first. A dead smith leaves a closed smithy, which makes player actions visible. A slow migration rule can come later as town data.
2. **Rule 13 wording.** Should rule 13 be widened to cover people as well as creatures? Recommendation: yes. It keeps one brain job and one presentation path for both.
