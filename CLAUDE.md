# Stabby rules

1. `Stabby.World` never references UnityEngine, System.IO file APIs, Console or
   System.Text.Json. A test enforces it. It must compile in Unity unchanged
   (netstandard2.1, C# 9, no records, no `init`).
2. One representation per fact. Ownership flows geology (rock) -> heightfield
   with its soil cover -> climate (rain and temperature) -> drainage graph
   (`Drainage`: fill, receivers, stack) -> hydrology (water surface, lakes,
   rivers) -> biomes -> features. Each stage reads the stages before it and never
   derives a second copy. A stage may compute working copies of another
   stage's data on its own intermediate input (erosion recomputes rain and
   drainage as the land changes); a working copy never leaves the stage and
   nothing reads it afterwards. World geometry is one solid field: the heightfield
   base plus an ordered list of sparse feature edits (overhangs, arches,
   caves) that add or carve solid only inside their bounds. An underground
   stage after hydrology turns cave graphs (chambers and tunnels) into
   sparse carve edits; underground water joins the one drainage graph
   through springs and sinks. One engine-free
   sample function reads that field at any point: the stored grid smoothly
   interpolated, plus river and shore profiles from hydrology and
   material-scaled detail. Meshes, collision and features all call it. Meshes
   sample on one global lattice, 1 m near the player and doubling per LOD
   ring, computed per chunk on demand; nothing finer than the stored grid is
   kept by default. A process may store a finer or extra field only with a
   stated reason: it is sparse, kept only where that process acts and never
   world-wide for a local need, and the change that adds it gives its size
   on disk at 2048 and why it cannot be derived on demand (rule 16). Special features (geyser cones, vent rims, basins) earn finer
   vertices: near-ring nodes inside a feature edit that asks for it sample
   the same field at 0.5 m, stitched crack-free to their neighbours. Chunks
   no feature touches
   take the heightfield fast path, which must match the general mesher vertex
   for vertex. Rock is one geology field, sampled by one engine-free
   function in rock coordinates (position carried by uplift, folds, tilt and
   faults). Formations are authored data: each region draws a column of
   them, and a formation gives rock kind, strength, layering, fracture and
   weathering. Erosion, block failure, soil, features and the shader all
   read that one answer, so the rock drawn is the rock that was eroded.
   Layering and repetition belong to a formation that authors them, never
   to the world. One material library serves every surface: rock from the
   geology sample, biome coats on upward faces.
3. Authored data lives in `content/` and is read only by `Stabby.Content`.
   Authored data is any content entry, its id and any per-kind table.
4. Every invariant of a generated world lives in `WorldChecks`. Tests and the
   CLI sweep both call it; add a check there before fixing the bug it
   catches. Validation of authored content lives with its loader.
5. Randomness only through `Rng.Stream(seed, "name")`, one named stream per
   purpose, so adding a stream never shifts another. Items and channels
   within a purpose derive from its stream or key through `Rng.Mix`, never
   from a raw seed or a shared literal seed. No `System.Random`, no
   trig in generation paths; Pow, Exp and Log go through `FMath`. Generation
   paths are the `Stabby.World` stages that build and place the world, not
   runtime code (herds, sky) or checks. Same seed +
   generator version is bit-identical on the same runtime and CPU
   architecture; small float drift across platforms is allowed, and host
   chunk sync (`WorldChunks`) corrects it.
6. Changing generation output bumps `WorldConfig.GeneratorVersion`. The
   version tells saves, peers and pinned outputs which world they hold.
7. No code comments, shaders included; reasons go in commit messages. A
   script may keep a short usage header. `tools/Stabby.Lint` runs
   in the tests and also requires Unity Game systems to be Burst `ISystem`
   unless `lint-allow.txt` gives a one-line reason.
8. Files are LF (`.gitattributes`).
9. This file is the architecture contract. Foundational changes to it need
   Zach's review; a PreToolUse hook asks before any edit. Stage outputs stay
   separable: sketch; terrain and hydrology, which `--rain` runs on uniform
   rain in place of climate; then climate, biomes and features.
10. The main thread schedules jobs, owns engine resources and applies
    finished results within a per-frame budget; it does not transform data.
    Generation, sync, meshing and other data work run in jobs or tasks, and
    main-thread engine calls (mesh upload, GPU buffers, lights, input) take
    only data a job has already prepared. Work too small to schedule is
    batched into a job once it grows. `tools/Stabby.Lint` rejects blocking
    waits, unchecked `Task.Result`, job `Complete` calls and main-thread
    query loops in runtime Unity code unless `lint-allow.txt` gives a reason.
    Managed background work starts only through `Workers`, one budget that
    leaves the graphics thread its core; the lint rejects any other thread,
    task or parallel loop start in game code unless `lint-allow.txt` gives a
    reason. Runtime game data is unmanaged
    (ECS components, blobs, native containers) so Burst and jobs can use it;
    managed code stays at load and network boundaries and converts once.
11. World objects have one definition in `content/objects.json`. Its kind
    (static, interactive, animated, structure) sets LOD, shadow, wind,
    animation and collision policy; parts may override traits. Placement is
    an engine-free stage after biomes with its own stream, stored per chunk.
    Large boulders are solid-field edits. Static collision is engine-free and
    shared with movement. Interactive objects keep stable ids and change only
    through host-authoritative deltas. Wind and animation run on the GPU and
    fade by screen size. Structures are built from a shared kit: standalone
    elements (an awning, a table) are objects of their own that any structure
    can reuse, and buildings join reusable structural modules (walls,
    corners, floors, roofs, frames) into one continuous-looking whole that
    merges into a single LOD element at distance. Blueprints nest: each
    places kit pieces or whole lower blueprints as single elements, so a
    building blueprint (an inn's shell) sits inside a site blueprint (its
    yard, stalls and signs), and a town places sites. Each level expands
    deterministically from its own stream. Dungeon and mine kits snap to
    one shared grid and place as nested blueprints whose volumes are carve
    edits. Assets are
    built in code. Material surfaces are shaders (procedural normals, cheap
    parallax) so files stay small, surfaces scale and materials share
    features. A surface whose pattern a shader cannot draw well or cheaply
    (masonry, plaster, paving, rock, timber, thatch, bark) may read a small
    tile that our own code makes from its entry in `content/materials.json`.
    The shader still does colour, wear, wetness and borders. All tiles share
    one size, one detail scale and one reading path. Each new one states its
    graphics memory and is shown beside its target picture. No downloaded,
    painted or AI-generated image ships as a surface.
    Every part names a material from the one library
    (`content/materials.json`). Use an existing material when it fits the
    role well. Otherwise add a new library entry that later objects can reuse,
    never an inline one-off colour. Textures hold only world fields baked from generation (heightfield,
    geology), shared noise, these code-made surface tiles, and
    code-generated atlases for repeated, distinct patterns such as leaves and
    lettering. Where an object meets the ground, both the object and the
    ground darken toward one contact colour derived from the terrain colour.
    Each ground part extends a buried skirt below its base, darkened to that
    colour, so no placement looks loose. A check fails any ground part
    that leaves no contact stamp.
    Structures also darken downward faces, gaps between pieces and inner
    seams. Normal and relief terms always carry organic noise, never clean
    lines. Most surface detail comes from normals, not albedo. Every
    material's procedural detail uses one shared frequency and screen-size
    octave fade, so apparent density is uniform. Materials choose pattern and
    strength, not scale. Exempt: texture-backed patterns (lettering, symbols,
    leaves), liquids, and rock bedding and jointing, whose scale is formation
    data.
12. Every detail threshold is a screen size (Punchy's DetailPolicy). One
    engine-free `Detail` gives `ScreenSize(sizeM, distanceM, ppm)`: an
    object's approximate size over its 3D distance from the camera, in
    reference pixels (1080 lines at the camera's FOV, so resolution never
    moves a boundary). Each kind's rule in `content/` holds separate
    thresholds per answer (geometry tier, fade, shadow, animation); tiers
    switch with hysteresis and blend through one shared crossfade. Graphics
    quality scales thresholds, never simulation; simulation ranges use a
    fixed reference FOV so every machine agrees. Grass reach, object
    spawn/stream ranges and terrain rings derive from it (`Reach` is the
    inverse); none is a fixed distance in metres. Exempt: physical ranges that are not
    detail (sound, interaction reach, collision) and the cell size of the
    shared fixed-metre spatial index (rule 16).
13. Creatures and people scale as populations, not individuals. All species,
    townsfolk included, share one
    data-driven brain job (parallel Burst, a per-frame spatial grid,
    staggered think phases scaled by screen size) and one presentation path.
    Adding a species or an NPC role is data in `content/`, never a new system.
    Herds and townsfolk beyond
    spawn reach exist only as plan data drawn from the shared clock, and they
    wake through the crossfade. No creature or NPC work may spike a single frame:
    spawning and building run within the shared per-frame budget.
14. Checks scale with the project. Every test and sweep check group has a
    time budget in `tools/scripts/time-budget.txt`; new tests and checks fit
    it, or the change raises it with the reason in the commit message.
    A test not listed there has the default budget, 10 s
    (`tools/scripts/budget.sh`).
    Feature tests run on a small authored world (`Sandbox` or `Mini`) unless
    the fact is about what generation makes by itself, and say why.
    Expensive invariants belong in sweep check groups, not per-seed tests.
    A check passes or fails by test results and new world violations. A
    violation main already has for the same seed, size and content is
    listed as known and does not fail. A failing test always fails. Going
    over budget is logged and flagged for a fix card, never reruns a test
    and never blocks a merge; only a hang (no test progress for 15 min)
    fails.
15. Any fixed limit that slows, drops or degrades work when hit counts how
    often it does. Each major system reports its work as counts (items checked per
    result), by kind of content. Each also reports its
    footprint (bytes on disk, managed, native and GPU). The daily check warns
    when a count jumps or a footprint grows more than 10%.
    Counters are compiled out of play builds.
16. Local features have local cost. Adding a feature must not add memory or
    processing to areas or feature kinds it does not touch. Local data lives
    in sparse tiles or compact records found through one shared fixed-metre
    spatial index. A dense world-wide field is allowed only when at least
    half its cells at 2048 hold real data (a value that differs from what
    the sampler returns without the field), or when measured lookup or
    render speed justifies it, and the commit says which. Feature records
    stay compact and shared; kind-specific data that fewer than half the
    records use is an optional payload, never a field every record carries.
    A field's resolution matches the fact it holds: regional facts are
    stored coarse. Each fact has one copy; GPU data is derived from it, and
    a transient copy while converting at load is allowed. Once 8192 worlds
    are a target, world-sized GPU data has bounded residency and streams
    and evicts with its chunks. Generation-only data is never saved,
    referenced or rebuilt during play; a check enforces it. World fields
    baked into textures (heightfield, geology) are play data: GPU copies
    derived from the stored fact. A change that
    adds a field or widens a shared structure reports its size on disk and
    in memory (managed, native, GPU) at 2048, its occupancy, and its
    measured growth per 4x world side.
