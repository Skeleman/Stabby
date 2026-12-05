# Reuse audit: shading, lighting, contact, materials

Read-only audit of the tree at `8cb46301`. Paths are relative to the repo root. Abbreviations: `R/` = `unity/Assets/Game/Resources/`, `V/` = `unity/Assets/Viewer/Shaders/`, `G/` = `unity/Assets/Game/`, `W/` = `src/Stabby.World/`.

Every finding has one class:

| Code | Class |
|---|---|
| OK | Already correctly shared |
| SPEC | Legitimately specialised |
| DUP | Duplicated implementation that should be consolidated |
| FRAG | Fragile cross-system coupling |
| MISS | Missing shared methodology that should be established before adding more content |

Counts: OK 8, SPEC 3, DUP 9, FRAG 10, MISS 4 (34 findings).

Anything marked *unverified* was not confirmed by reading the code.

## Shader families and what they include

| Family | File | Shared includes used |
|---|---|---|
| Terrain | `V/VertexLit.shader` | TerrainMaterials, Contact, LocalLights, FarShade, Look, Sky, Clouds, CastProbe, Clock, TerrainStitch, Wind |
| Object | `R/Object.shader` | TerrainMaterials, Contact, LocalLights, FarShade, CaveSky, Look, Clouds, CastProbe, Bark |
| Foliage | `R/Foliage.shader` | TerrainMaterials, Contact, LocalLights, FarShade, CaveSky, Clouds, Clock, Bark, Wind |
| Creature | `R/Creature.shader` | TerrainMaterials, Contact, LocalLights, CaveSky, Look, Clouds, CastProbe |
| Grass | `R/GrassBlade.shader`, `R/GrassScatter.compute` | LocalLights, CaveSky, Look, Clouds, Clock, Wind; compute: Contact, TerrainMaterials |
| Water | `V/Water.shader` | LocalLights, CaveSky, Look, Sky, Clouds, CastProbe, Clock, ShadowTexel |
| Fall mist | `V/FallMist.shader` | Clock, ShadowTexel, Wind |
| Precipitation | `R/Precip.shader` | CaveSky |
| Glow | `R/Glow.shader` | none |
| Sky, cloud map | `R/Sky.shader`, `R/CloudMap.shader` | Sky, Clouds |

## 1. Lighting

### Light selection and budget (C#)

| Id | Finding | Evidence | Class |
|---|---|---|---|
| L1 | One selection path for all lights. Emitters are created in two places only and all are ranked by the same engine-free budget (caps, tiers, hysteresis, crossfade) with the tier limited by the screen size of the light's range. | `W/LightBudget.cs` (`Caps`, `Rank`, `Step`); `W/ObjectDefs.cs:32-38` (`LightKind` thresholds), `:217` (default caps); `G/Lights.cs:19`, `:74`, `:282-284`; emitter sites `G/Objects/ObjectView.cs:818-844` and `G/PlayerLight.cs:58`; presenter `G/LightPresenter.cs:68-106` | OK |
| L2 | A light entity lives as long as its object chunk is resident, not as long as the light is worth showing. Emitters are built once when a chunk first loads (`lights = !loaded[pick]`) and destroyed when the chunk unloads. The load ring is the largest object reach plus one chunk span; it is not derived from the light kind's glow threshold. A light whose glow tier would still be visible past that ring disappears with the chunk, while a far representation of its building may remain. No rule or test relates the two distances. Which far representations outlive the ring is unverified. | `G/Objects/ObjectView.cs:961`, `:766-770`, `:905-912`, `:930-937`, `:86` (`UnloadReach = 1.5`), `:1286-1287` | FRAG |
| L3 | Precipitation has its own light list. The presenter picks the nearest four non-sky point lights and uploads them as two arrays; the shader evaluates them with its own falloff. This bypasses the budget ranking and the shared local-light loop, so a light that the budget demoted can still light rain, and the reverse. | `G/LightPresenter.cs:109-138`; `R/Precip.shader:22-34` (`FireLight`); shared loop `V/LocalLights.hlsl:4-41` | DUP |

### Lighting evaluation (HLSL)

| Id | Finding | Evidence | Class |
|---|---|---|---|
| L4 | The local light loop is one include, used by six families. | `V/LocalLights.hlsl:4`, `:20`, `:24`; callers `R/Object.shader:862`, `R/Foliage.shader:356`, `R/Creature.shader:247`, `R/GrassBlade.shader:88`, `V/VertexLit.shader:337-338`, `V/Water.shader:381`, `:783` | OK |
| L5 | Cloud shadow and deck fog (`StabbyDeckMix`) come from one include and wrap the final colour of all six lit families. | `V/Clouds.hlsl:472`; callers at the `return` of each family (`R/Object.shader:863`, `R/Foliage.shader:357`, `R/Creature.shader:249`, `R/GrassBlade.shader:89`, `V/VertexLit.shader:339`, `V/Water.shader:417`, `:912`) | OK |
| L6 | Shadow texel fade is shared by the two families that need it. | `V/ShadowTexel.hlsl:14`; `V/Water.shader`, `V/FallMist.shader` | OK |
| L7 | Ambient part done: `HemiAmbient` in `V/Common.hlsl` owns the sky/ground globals and the fallback, all five families call it, and the lint `ambient fallback` constant stops a copy. The ground bounce block below remains. The hemisphere ambient term was written out per family. Object, Foliage and Creature carry the same expression including the same fallback colours `(0.25, 0.24, 0.22)` and `(0.45, 0.5, 0.58)`; GrassBlade and terrain have it without the fallback. The ground bounce block (biome colour, sand blend, `BounceGround`, sun-lit ground, height fade `2.5 * size + 2`) is copied between Object and Creature and differs only by one 0.5 factor. Foliage and grass take no ground bounce. | Ambient: `R/Object.shader:861`, `R/Foliage.shader:348`, `R/Creature.shader:243`, `R/GrassBlade.shader:85`, `V/VertexLit.shader:335`. Bounce: `R/Object.shader:851-859`, `R/Creature.shader:234-242` | DUP (bounce only) |
| L8 | Two fog colours for opaque families. Terrain and water fade to the view-direction horizon colour (`StabbyFogColor`); Object, Foliage, Creature and GrassBlade fade to the flat `unity_FogColor`. When the horizon colour is active a distant building and the hill under it fade to different colours. Precip and FallMist use plain engine fog without the deck mix; Glow fades to black (additive, justified). Visual size of the seam is unverified. | `V/Sky.hlsl:37-45`; `V/VertexLit.shader:78`, `:339`; `V/Water.shader:417`, `:912`; `R/Object.shader:863`, `R/Foliage.shader:357`, `R/Creature.shader:249`, `R/GrassBlade.shader:89`; `R/Precip.shader:116`, `V/FallMist.shader:210`, `R/Glow.shader:52` | DUP |
| L9 | Cave darkness: object-like families sample the 3D texture through `CaveSky`; terrain uses a per-vertex darkness baked into the mesh and scaled by the same off switch. Terrain already carries the value, so its own path is justified, but nothing checks that the two sources agree where an object stands on cave floor. Glow and FallMist do not read cave darkness. | `V/CaveSky.hlsl:9-14`; `V/VertexLit.shader:76-77`, `:336`; `R/Object.shader:849`, `R/Foliage.shader:278`, `R/Creature.shader:232`, `R/GrassBlade.shader:82`, `V/Water.shader:379`, `:761`, `R/Precip.shader:105` | SPEC |
| L10 | Far shade (terrain shadow beyond the shadow distance) is applied by terrain, Object and Foliage only. Creature, GrassBlade and Water skip it with no stated rule. Grass and creatures are near-only, so the gap may never show; a far water sheet next to far-shaded terrain can (unverified). | `V/FarShade.hlsl:20`; `V/VertexLit.shader:332`, `R/Object.shader:848`, `R/Foliage.shader:277`; no include in `R/Creature.shader`, `R/GrassBlade.shader`, `V/Water.shader` | MISS |
| L11 | The look grade (`LookColor`, saturation limit) is applied by terrain, Object, Creature, GrassBlade and Water. Foliage never calls it, so trees and bushes escape a global look control that everything around them obeys. Each family assembles its own final line (grade, sun, ambient, local lights, sheen, fog, deck mix), which is how one step went missing. | `V/Look.hlsl:8-18`; callers `R/Object.shader:862`, `R/Creature.shader:247`, `R/GrassBlade.shader:88`, `V/VertexLit.shader:337`, `V/Water.shader:393`, `:768`; `R/Foliage.shader:356` has none | MISS |
| L12 | Water repeats its own body-light expression in both passes, and re-types the sheen normalisation `(e + 8) / 25.13` that `LookSheen` owns. | `V/Water.shader:393`, `:768`, `:808`; `V/Look.hlsl:26` | DUP |
| L13 | The shader clock has two writers with different wrap periods (3600 s and 86400 s) for the same global. Which one wins depends on system order. | `G/DayNight.cs:66`; `G/Terrain.cs:1484-1489`; reader `V/Clock.hlsl:6` | FRAG |
| L14 | Shader globals have no registry. About a dozen C# files set `_Stabby*` globals by string literal or a per-file `PropertyToID`; each shader re-declares the globals it reads. A renamed or re-packed global fails silently. | Writers: `G/DayNight.cs:32`, `:66-153`, `G/Terrain.cs:1482-1503`, `G/CaveDark.cs:50-70`, `G/FarShade.cs:44-105`, `G/Objects/ContactField.cs:59`, `:160-165`, `G/Precip.cs:34-82`, `unity/Assets/Viewer/TerrainLook.cs:116-158`. Re-declarations: `V/VertexLit.shader:26-36`, `R/Object.shader:57-72` | MISS |

Legitimately different material responses, which should stay in their families: foliage translucency and back glow (`R/Foliage.shader:347-356`), water body, refraction and glints, creature wrap, rim and eye highlight (`R/Creature.shader:245-248`), ice wrap in Object (`R/Object.shader:862`), terrain wrap and glint (`V/VertexLit.shader:337-338`), emissive Glow.

## 2. Contact darkening and AO

| Id | Finding | Evidence | Class |
|---|---|---|---|
| C1 | One contact rule in one include. Objects (rocks, kit pieces, buildings, landmarks, cave pieces), foliage and creatures call `ContactObject`; terrain calls `ContactGround`; the band width comes from one function. | `V/Contact.hlsl:75`, `:94-109`; `R/Object.shader:836-842`, `R/Foliage.shader:336`, `R/Creature.shader:227`, `V/VertexLit.shader:329` | OK |
| C2 | One stamping path on the C# side. Every part of every object definition adds contact columns through the same function; cave pieces differ only in which side they stamp (floor, ceiling, both) and which channel. A fault check reports parts that leave no stamp. Creatures do not stamp the ground (unverified). The test that calls the fault check was not read. | `W/Objects.cs:1007-1011`, `:1013`, `:1026-1036`, `:1053-1057`, `:1071-1088`; `G/Objects/ContactField.cs` | OK |
| C3 | Grass takes contact in the scatter compute (`ContactAt`), because blades have no per-pixel ground height. | `R/GrassScatter.compute:72`, `:123`; `V/Contact.hlsl:64` | SPEC |
| C4 | A second, parallel ground darkening sits beside the shared rule in three families, each with its own constants: Object `lerp(0.85, 1, smoothstep(0, min(min(0.9, 0.6 * size), thick), above))`, Foliage `lerp(0.6, 1, smoothstep(0, min(1.2, 0.5 * size), above))`, Creature `lerp(0.8, 1, smoothstep(0, min(0.6 * size, 0.5), above))`. Bands reach 0.9 m and 1.2 m, wider than the shared 0.5 m cap. Related per-family exceptions: Foliage calls the overload without thickness (thickness becomes 1e4, so thin stems are not narrowed) and gates on `above < 1`; Object and Creature pass thickness. This is the per-type exception the standing contact rule forbids. | `R/Object.shader:846`, `R/Foliage.shader:344-345`, `R/Creature.shader:230`; `V/Contact.hlsl:94-97`, `:116-124`; `R/Foliage.shader:336` | DUP |

In-flight lane: the `contact-darkening` worktree (head `94b634aa`) has only a capture harness uncommitted (`G/Editor/GameCapture.cs` modified, new `G/Editor/GameCapture.ContactLook.cs`). It has not yet changed `Contact.hlsl` or any shader, so C4 is still open; card 6 below should be folded into that lane rather than run beside it.

## 3. Materials

### Helpers and noise

| Id | Finding | Evidence | Class |
|---|---|---|---|
| M1 | Terrain material logic, organic noise and bark are single includes reused by terrain, Object, Foliage, Creature and the grass compute. | `V/TerrainMaterials.hlsl`, `V/Organic.hlsl:10-28`, `V/Bark.hlsl:9`, `:31` (no include guard); include table above | OK |
| M2 | A shader lint already exists: private noise frequencies and non-palette colour literals in the Object shader are rejected. It has no rule against a function defined in two files, and its exemption list contains exactly the files where the copies below live. | `tools/Stabby.Lint/Linter.cs:15-18`, `:80-81`, `:430-433`, `:445-493` (exempt list `:451`); `tests/Stabby.World.Tests/LintTests.cs:63-88` | OK |
| M3 | `ToLinear` is defined identically five times. | `R/Creature.shader:128`, `R/Foliage.shader:210`, `R/Object.shader:74`, `V/VertexLit.shader:38`, `R/GrassScatter.compute:15` | DUP |
| M4 | The 4x4 Bayer dither matrix is defined five times. | `R/Creature.shader:85-88`, `R/Foliage.shader:56-59`, `R/Object.shader:33-36`, `V/FallMist.shader:235-238`, `V/Water.shader:951-954` | DUP |
| M5 | The luma weights are typed inline at least nine times, and one site uses different weights `(0.3, 0.59, 0.11)`. | `V/Contact.hlsl:15`, `:32`, `:51`, `:71`, `:106`; `V/Look.hlsl:16`; `V/VertexLit.shader:322`; `R/Object.shader:860`; `V/LocalLights.hlsl:41` | DUP |
| M6 | Water and FallMist each define the same gradient noise (`Grad`, `Noise`), the same rotation matrix `Turn` and the same `ScreenPx` helper (constant 540). | `V/Water.shader:17`, `:27`, `:72`, `:350`; `V/FallMist.shader:21`, `:24`, `:34`, `:47` | DUP |
| M7 | Wind, clouds, precipitation and stars keep small private hashes. Their domains differ (time-varying gusts, 3D cloud volume, per-particle ids, sky direction) and none of them must match another family. | `G/Grass/Wind.hlsl:6-29`, `V/Clouds.hlsl:16`, `:26`, `R/Precip.shader:49`, `:55`, `R/Sky.shader:30` | SPEC |

### Numeric contracts between C# and HLSL

No generator for shared C# and HLSL constants exists (no generated header, no `.gen.` file). Three text-match tests are the only drift protection (`tests/Stabby.World.Tests/BiomeBorderTests.cs:117-125`, `tests/Stabby.World.Tests/WaterSwellTests.cs:203-210`, `LintTests.cs`).

| Id | Contract | C# side | HLSL side | Guard | Class |
|---|---|---|---|---|---|
| M8 | Biome border lattice hash, mirrored on purpose | `W/BiomeBorder.cs:99` | `V/TerrainMaterials.hlsl:29`, `:38` | text test | FRAG |
| M9 | Object family codes in base alpha: glow `0.05 + 0.2`, pattern step `0.22`, ice `0.48 + 0.015`, own stone `0.0125 / 0.019 / 0.022`, otherwise the shape id, leaves `2` | `G/Objects/ObjectView.cs:308-318` | `R/Object.shader:120`, `:678`, `:690`, `:693`, `:735-736`, `:749`, `:827`, `:860` (thresholds such as `> 0.475`, `> 0.26`, `> 0.006`, `> 0.016`, `> 0.0205`, `< 1.5` re-typed) | none | FRAG |
| M10 | Structure material id and flags packed in `tone`: id in `tone.x / 2`, flags 64 drape, 32 mossy, 16 flat in `tone.w` | ids `W/StructureKit.cs:7` (0-6, 8, 9, 11, 12) and `W/Campsite.cs:7` (7, 10, 13), declared in two files; packing `W/Structures.cs:177` | `R/Object.shader:350` then literal branches `mat == 1..13` (`:361-634`); flags `:108`, `:655-660`; range test `>= 7 && <= 10` means "follows the bed" (`:108`) | none | FRAG |
| M11 | Kit palette offsets: 13 named groups flattened into 50 colours; group order differs from material id order | `W/Materials.cs:371-373`, `:381-389`, count check `:498`; upload `unity/Assets/Viewer/TerrainLook.cs:157-158`; terrain colours also read by literal index (`s.Sinter[0..14]`, `TerrainLook.cs:116-158`) | 65 literal `_StabbyKit[N]` / `_StabbyKitSrgb[N]` indices in `R/Object.shader` (for example `:634`) | count only; no index-to-name check found | FRAG |
| M12 | Terrain vertex bits: skirt 4096, glass 8192, boulder 16384, coat fraction in `frac`, byte fields | `G/Terrain.cs:145`, `:852`, `:877` | `V/VertexLit.shader:60-77` | none | FRAG |
| M13 | Liquid table: 16 liquids times 10 rows, row meaning by position | `unity/Assets/Viewer/TerrainLook.cs:510-531`, upload `:138` | `V/Water.shader:11` (`[160]`), `:15` (`id * 10 + row`), literal row numbers at call sites | none | FRAG |
| M14 | Swell train lengths (7 values) plus derived tables | `W/WaterSwell.cs:20` | `V/Water.shader:81-84` | only the fine-swell threshold is text-checked | FRAG |
| M15 | Creature tone codes: `> 1.5` dark, `0.5..1.5` accent, eye when `tone.w > 0.5` | writer not read (unverified) | `R/Creature.shader:196-206` | none | FRAG |
| M16 | No shared definition for any of M9 to M15. Each new material, kit colour or flag needs matching hand edits on both sides, and a kit colour inserted mid-list silently shifts every later index. | as above | as above | | MISS |

## Inheritance and integration completeness

For each specialised system: (1) what it implements itself, (2) shared systems consumed, (3) policies it must obey, (4) neighbours it must connect with, (5) tests.

**Cave lights (crystal, skylight, fungus, lava)**
1. Placement along cave lists (`W/CaveObjects.cs:29`, `:199-210`).
2. Object library light definition, `LightsIn`, light budget, presenter.
3. Light budget and screen-size tiers: obeyed. Lifecycle: chunk residency (L2).
4. Cave darkness texture, cave floor contact channel 2 (`W/Objects.cs:1053`), surface daylight at skylights.
5. `tests/Stabby.World.Tests/CaveTests.cs:518` counts emitted cave lights. No test of tier or lifetime against cave visibility.

**Lanterns, torches, fire pits, shrine lanterns (structure lights)**
1. Anchor positions and lift per piece (`W/Lanterns.cs:5`, `:26`, `:44`, `:55-65`; `W/Campsite.cs:102`; `W/Shrine.cs:104`; `W/StructureKit.cs:495`, `:532`).
2. `StructureLight` anchors (`W/Structures.cs:24`), `AddLights` (`W/Objects.cs:1130-1146`), light kinds, budget, presenter, glow billboards.
3. Budget, tiers, shadow priority: obeyed through `LightKind`. Lifecycle: the light follows the chunk of its owning object (L2); a lantern on a 1 m post and a lantern on a house share that rule, but the house may keep a far representation after the light is gone.
4. Owning building's LOD and fade; lane and settlement far views; precipitation lighting (L3).
5. `LightBudgetTests` cover ranking, caps, step-down, stickiness and crossfade (`tests/Stabby.World.Tests/LightBudgetTests.cs:18`, `:164`, `:182`, `:194`, `:213`, `:237`). No test relates light lifetime to owner visibility. Editor captures exist but are not automated.

**Player light**
1. Follows the player (`G/PlayerLight.cs:58`).
2. Same emitter, budget and presenter.
3. Budget: obeyed.
4. None beyond the budget.
5. None specific.

**Glow billboards**
1. Additive quad, fades to black in fog (`R/Glow.shader:52`).
2. Instanced by the presenter from budget tiers (`G/LightPresenter.cs:91-106`, `G/Lights.cs:336-348`).
3. Tier crossfade: obeyed. Cave darkness and deck fog: not read (possibly correct for an emitter; unverified).
4. The Unity light it replaces at the tier boundary.
5. `SwapsCrossfadeAndNeverExceedTheCapMidFade` covers the budget side only.

**Precipitation**
1. Particle motion, shelter test (`R/Precip.shader:39-45`), own light list (L3).
2. CaveSky.
3. Light budget: bypassed. Fog: plain engine fog, no horizon colour or deck mix (L8).
4. Local lights, shelter map, cave mouths.
5. None found.

**Foliage (trees, bushes, impostors, unique vegetation)**
1. Translucency, back glow, leaf ambient tint, impostor self-shadow, wind.
2. TerrainMaterials, Bark, Contact, LocalLights, FarShade, CaveSky, Clouds.
3. Contact rule: partly (C4, no thickness). Look grade: missing (L11). Fog colour: flat (L8). Ground bounce: none (L7).
4. Impostor to mesh fade; trunk meeting ground; canopy against terrain in far shade.
5. None found for shading. Lint covers frequencies only.

**Grass**
1. Blade shape, back light, per-blade occlusion.
2. Wind, CaveSky, Look, LocalLights, Clouds; contact and biome colour in the compute.
3. Far shade: none (L10, near-only so acceptable). Fog: flat (L8).
4. Terrain colour under the blades; contact field.
5. None found.

**Water (curtain and sheet)**
1. Body colour, refraction, swell, foam, glints, falls.
2. Look, Sky fog, CaveSky, LocalLights glint, Clouds, ShadowTexel, CastProbe.
3. Far shade: none (L10). Sheen maths re-typed (L12). Liquid table by position (M13).
4. Shoreline terrain, fall mist, wakes, cave water.
5. `WaterSwellTests` (swell maths and one shader threshold). No shading test.

**Fall mist**
1. Mist sprites with own noise (M6).
2. Clock, Wind, ShadowTexel.
3. Fog: plain engine fog; cave darkness: not read.
4. Water falls, cave interiors.
5. None found.

**Creatures**
1. Fur detail, wrap, rim, eye highlight, tone codes (M15).
2. TerrainMaterials, Contact, LocalLights, CaveSky, Look, Clouds.
3. Contact rule: obeyed, plus own AO band (C4). Far shade: none (L10). Fog: flat (L8).
4. Ground under feet, cave darkness.
5. None found for shading.

**Kit, landmark and cave-piece materials (Object shader)**
1. Per-material surface detail for each kit id.
2. TerrainMaterials, Organic, Bark, kit palette, Contact, all lighting includes.
3. Material library: colours obey the palette lint; ids, offsets and flags are hand-synchronised (M9 to M11). Contact: shared rule plus own AO band (C4).
4. Terrain at the footing (bed-following materials by id range, `R/Object.shader:108`), neighbouring pieces of other materials.
5. Kit colour lint (`tools/Stabby.Lint/Linter.cs:80-81`). No test ties ids or offsets to names.

**Terrain**
1. Strata, coats, relief, per-vertex cave darkness, horizon fog in the vertex stage.
2. TerrainMaterials, Contact (`ContactGround`), LocalLights, FarShade, Look, Sky, Clouds.
3. All obeyed; it is the reference the other families should match.
4. Every object footing; water edge; far terrain.
5. `BiomeBorderTests` (border hash). No test of agreement with object families at the seam.

## Proposed cards

Ordered smallest and highest leverage first.

**1. Common shader helpers and a duplicate-definition lint (S)**
- Shared: one `Common.hlsl` with `ToLinear`, the Bayer matrix, one luma constant, `ScreenPx`, `Turn`, and the Water/FallMist gradient noise.
- Propagation proof: the five `ToLinear` and five Bayer copies, nine luma sites, and the Water/FallMist pair (M3 to M6) all resolve to the include; no local definition remains.
- Guard: extend the shader pass in `Stabby.Lint` to fail when a function name or a known constant (luma weights, Bayer rows) is defined in more than one shader file; remove Water and FallMist from the exemption list for this rule.
- Stays specialised: wind, cloud, precipitation and star hashes (M7), listed in the allow-list with a reason.

**2. Family coverage lint for shared shading steps (S)**
- Shared: a table in the lint naming, per lit family, the shared calls it must make (`CaveSky`, `FarShade`, `LocalLights*`, `LookColor`, `StabbyDeckMix`, contact) or an explicit waiver with a reason.
- Propagation proof: the table reproduces today's gaps as waivers or failures: Foliage without `LookColor` (L11); Creature, GrassBlade, Water without `FarShade` (L10); Glow, Precip, FallMist without deck mix.
- Guard: the lint itself; a new shader file without a row fails.
- Stays specialised: which steps a family waives, once written down.

**3. One finishing function: grade, ambient, fog, deck mix (S to M)**
- Shared: `StabbyAmbient(n, bounce, sky)` with the single fallback, and `StabbyFinish(c, wp, fogFactor, sky)` that applies the one fog colour and deck mix. Decide one fog colour (horizon or flat) for all opaque families.
- Propagation proof: Object, Foliage, Creature, GrassBlade, terrain and Water end in the same call; a capture of a building on a far hill shows one fog colour; Foliage picks up the look grade.
- Guard: lint forbids `MixFogColor(`, `unity_FogColor` and the fallback ambient constants outside the include.
- Stays specialised: each family's direct-light response (translucency, wrap, rim, water body, ice). Glow keeps fading to black.
- Note: this changes how far objects and foliage look, so it needs before and after shots.

**4. Shader global registry and a single clock writer (S)**
- Shared: one C# class holding every `_Stabby*` property id; one include declaring the globals read by more than one family. Remove the second clock writer or give it a distinct name (L13).
- Propagation proof: all `SetGlobal*` call sites listed in L14 use the registry; per-shader re-declarations disappear.
- Guard: lint fails on a `"_Stabby` string literal outside the registry, and on a global declared in HLSL with no registry entry or with two writers.
- Stays specialised: per-material and instanced properties (`_BaseColor`, `_Fade`, `_Leaf`, `_Imp`, `_Thin`).

**5. Precipitation lights from the budget (S)**
- Shared: the precipitation light arrays are filled from the budget's ranked result (top lights at Unshadowed tier or better) instead of a separate nearest-four scan; falloff constants come from the shared include.
- Propagation proof: campfire, torch, lantern, player light and cave lights light rain exactly when they light the ground.
- Guard: an engine-free test that the precipitation set is a subset of the lights the budget keeps lit.
- Stays specialised: the cheap per-particle evaluation (no shadows, four lights).

**6. One ground AO inside the contact rule (M, inside the contact-darkening lane)**
- Shared: a single `ContactAo(size, thick, above, n)` in `Contact.hlsl`; every family passes thickness.
- Propagation proof: rocks, kit pieces, buildings, landmarks, trees, bushes and creatures show the same band width for the same size; the three private expressions in C4 are gone.
- Guard: lint forbids `smoothstep(0, min(` style height-above-ground darkening outside `Contact.hlsl` (or, simpler, forbids the identifier `above` feeding an `ao` term outside the include), plus the lane's capture harness.
- Stays specialised: grass contact in the compute; ceiling and two-sided stamping for cave pieces.

**7. Generated shared ids header with a drift check (M)**
- Shared: a small generator (or a checked-in header verified by a test) that emits HLSL constants from the engine-free definitions: material ids (moved into one enum), kit palette offsets by name, base-alpha family codes, tone flags, terrain vertex bits, liquid row names, swell train table, creature tone codes.
- Propagation proof: the 65 literal kit indices, the `mat == N` branches, the alpha thresholds and the liquid row numbers are replaced by names; inserting a kit colour mid-list changes no shader text.
- Guard: a test regenerates the header and fails on any difference; lint forbids `_StabbyKit[<digit>`, `mat == <digit>` and bare bit masks in shaders.
- Stays specialised: the per-material surface code itself.

**8. Light lifetime follows a stated rule (M)**
- Shared: one policy for when a light entity exists, derived from its own glow threshold and its owner's visibility rather than from object-chunk residency alone (L2).
- Propagation proof: post lanterns, building lanterns, torches, fire pits, shrine lanterns and cave lights all appear and disappear by the same rule; a lit building seen from far keeps at least its glow while it is drawn.
- Guard: an engine-free test over every definition with a light: the distance at which its glow tier ends is not beyond the distance at which the entity is destroyed, and the owner is never drawn without its light inside that range.
- Stays specialised: placement of each light on its piece; the player light.
