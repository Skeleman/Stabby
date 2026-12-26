# Object density baseline

Placed objects at 1x, 1.5x and 2x density, on 3 seeds and 6 views: 54 rows in
`out/perf/density.csv`. GeneratorVersion 237. The multiplier is a no-op at 1x,
so 1x generation output is unchanged.

## Reproduce

Bake one map per seed and density. `--density` scales `PerHectare` for
non-edit, non-structure defs (`ObjectLibrary.ScaleDensity`), and the map gets a
`-d<k>` suffix:

```
dotnet run -c Release --project tools/Stabby.Cli -- bake --seed 3 --size 2048 --density 1.5
```

Run one capture per seed and density:

```
STABBY_CAPTURE_ONLY=density STABBY_SEED=3 STABBY_OBJECT_DENSITY=1.5 \
  "$UNITY" -batchmode -projectPath unity -executeMethod Stabby.Game.Editor.GameCapture.Run
```

- Seeds: 3, 14, 12. Densities: 1, 1.5, 2.
- Views: forest, settlement, canyon, nearcliff, mixed, far. Each view has a
  line in `out/perf/density-poses-seed<S>.txt`; see "Pose files" below.
- Settings: quality high, 1920x1080, FOV 60, D3D11, precipitation 0, cloud
  cover 0.45. Capture phase 1370, with twice the usual timeout.
- Each view runs in this order:
  1. Settle 240 frames, wait until every object and plant around the eye is
     drawn (`ObjectViewSystem.SettledAround`), then take a shot.
  2. Time 120 frames.
  3. Run `BenchSplit` 3 times and keep the median. Each run is 60 `cam.Render`
     calls (`render_submit_ms`) followed by a 1 px `ReadPixels` stall
     (`render_gpu_wait_ms`); `render_ms` is their sum.
  4. Measure `objsys_lod_ms` (ObjectLodSystem, 30 updates) and
     `objsys_load_ms` (the `ObjectView.LoadChunks` marker).
  5. Repeat the render with sun shadows off and with `cullingMask 0`. The
     shadow columns are the difference between shadows on and shadows off.
- Code: `unity/Assets/Game/Editor/GameCapture.DensityBench.cs`.

### Pose files

The density bench, the frame budget (`STABBY_BUDGET_POSES`) and the F7 key of
a dev build (`STABBY_POSES`) read the same lines:
`name mark x y z qx qy qz qw`.

- `y` is `ground+21.9`, in metres above the ground at that point. A plain
  number is a height above the sea and goes stale with the next generator
  version.
- Mark `1` uses the numbers as they are. Mark `rule` picks the view again from
  the world in every run; the numbers are the last pick, for F7.
- A view the bench finds no line for is picked once and written with mark `1`.
- After a world change, `density-check.sh --poses town,canyon` picks the named
  `rule` views again, and any other view whose eye is in rock or under water,
  and leaves a picture of each view in `out/unity/game`. Look at the pictures:
  only they show whether a view still shows its subject.
- Every run prints the poses it used (`density pose`, `budget pose`). For a
  main | branch pair, or to compare densities, give those lines with mark `1`
  to all runs: the forest view is picked by its trees, so it can move.
- An eye inside the ground or rock ends the run with one line that names the
  pose, and no picture. F7 shows that line and stays where it is.
- A line whose numbers are not all finite (`NaN` as a height in older files)
  ends the run with one line that names the file, the line and the field. F7
  shows that line. Write `ground+3` for the 3 m that `NaN` stood for.

## Column health

| status | columns |
|---|---|
| dead (0 in 54/54 rows) | `gpu_frame_ms`, `ftm_gpu_ms`, `draw_calls`, `batches`, `setpass`, `triangles`, `shadow_draws`, `shadow_triangles`, `shadow_casters`, `working_set_mb`. In batch mode, `UnityStats` and the GPU frame-timing recorders read 0. |
| constant or not meaningful | `object_chunks` is always 1024 because the whole map stays resident, so the resident-chunk axis never varied. `eg_upload_kb` is always 0.2 (steady state). `object_recollects` accumulates across views within a run. `eg_gpu_mb` steps with buffer capacity and does not track usage. `frame_ms` and `cpu_main_ms` stay at 3-7 ms whatever the density. `system_mb` is noisy. |
| live shadow measure | `eg_shadow_instances` and `eg_shadow_draw_commands`: plausible and non-zero. Shadow casters are 32-99% of `eg_instances`; in canyon, 296 objects are in the frustum but 66k EG instances are drawn, 65.7k of them shadow instances. These 2 columns were added after the first run, so seed 3 at 2x has no shadow values (rows 2-7); 48 of 54 rows have them. |

## Per view (mean of 3 seeds; render and gpu wait as median of seeds)

Each cell reads 1x / 1.5x / 2x.

| view | render ms (median) | gpu wait ms (median) | submit ms | EG instances | EG draws | frustum objects | object entities | LodJob ms |
|---|---|---|---|---|---|---|---|---|
| forest | 12.4 / 13.6 / 75.9* | 9.1 / 9.9 / 71.2* | 3.22 / 4.09 / 4.23 | 46k / 73k / 86k | 3.56k / 4.00k / 4.13k | 21k / 36k / 35k | 179k / 269k / 356k | 0.53 / 0.88 / 1.11 |
| settlement | 16.7 / 20.1 / 33.6* | 12.9* / 16.1 / 29.1* | 3.65 / 4.02 / 4.44 | 53k / 79k / 105k | 4.14k / 4.52k / 4.40k | 20k / 29k / 39k | 186k / 278k / 370k | 0.59 / 0.91 / 1.23 |
| canyon | 7.7 / 9.2 / 9.8 | 5.5 / 5.7 / 5.8 | 2.74 / 3.27 / 3.66 | 40k / 60k / 80k | 3.10k / 3.54k / 3.56k | 6.1k / 9.1k / 12.1k | 169k / 253k / 337k | 0.48 / 0.76 / 1.13 |
| nearcliff | 11.1 / 11.6 / 40.2* | 7.4 / 7.7 / 35.6* | 3.26 / 3.58 / 4.19 | 40k / 59k / 77k | 3.50k / 3.86k / 4.11k | 13k / 19k / 26k | 189k / 284k / 380k | 0.61 / 0.91 / 1.30 |
| mixed | 10.7 / 11.6 / 12.1 | 6.4 / 7.5 / 7.7 | 4.17 / 4.35 / 4.51 | 45k / 67k / 88k | 3.80k / 4.06k / 3.94k | 28k / 41k / 55k | 189k / 283k / 383k | 0.66 / 0.98 / 1.36 |
| far | 8.4 / 11.1 / 10.1 | 5.7 / 7.0 / 6.1 | 3.07 / 3.75 / 3.71 | 38k / 57k / 75k | 3.70k / 4.28k / 4.22k | 14k / 20k / 27k | 168k / 251k / 335k | 0.52 / 0.79 / 1.03 |

`*` marks a median affected by GPU stall spikes (see Stability). Shadow EG
instances, 1x / 1.5x / 2x:

| view | forest | settlement | canyon | nearcliff | mixed | far |
|---|---|---|---|---|---|---|
| shadow instances | 21k / 32k / 49k | 30k / 45k / 69k | 33k / 49k / 80k | 23k / 35k / 60k | 16k / 23k / 32k | 21k / 31k / 44k |

## Scaling split (mean over all rows, 1x to 2x)

**Grows with placed objects:**

| metric | 1x | 2x | ratio |
|---|---|---|---|
| placed objects (map total) | 1.76M | 3.45M | 1.96x |
| resident objects | 377k | 748k | 1.98x |
| object entities | 180k | 360k | 2.00x |
| EG chunks | 5.1k | 10.0k | 1.95x |
| LodJob ms | 0.56 | 1.19 | 2.11x (about 3.2 ns per entity) |
| EG upload peak KB | 3.6k | 6.8k | 1.89x |
| native MB | 5672 | 5972 | 1.05x (+300) |
| managed MB | 1382 | 1477 | 1.07x (+95) |
| gfx MB | 1642 | 1708 | 1.04x (+66) |
| spawn ready s | 8.50 | 9.04 | 1.06x |

**Grows with visible objects:**

| metric | 1x | 2x | ratio |
|---|---|---|---|
| frustum objects | 16.8k | 32.2k | 1.92x |
| EG instances (includes shadow passes) | 43.7k | 85.1k | 1.95x |
| EG shadow instances | 23.9k | 55.9k | 2.34x |
| EG batches | 209 | 262 | 1.25x |
| EG draw commands | 3.63k | 4.06k | 1.12x |
| submit ms | 3.35 | 4.12 | 1.23x (+0.77) |
| gpu wait ms (median of all rows) | 6.5 | 7.9 | 1.20x, excluding spikes |

**Grows with resident chunks:**

| metric | 1x | 2x | ratio |
|---|---|---|---|
| object chunks | 1024 | 1024 | always the full map |
| LoadChunks ms | 0.207 | 0.205 | flat |

LoadChunks costs 0.2 ms at every density because it scans all 1024 chunks each
frame (audit item 2). This bench cannot separate the chunk axis further until
residency is limited by reach.

Draw commands and batches grow slowly because Entities Graphics instances them
well. Instance count, shadow casters and per-entity CPU work are what double.

## Stability

The GPU wait is bimodal. Normal values are 4-12 ms; stall spikes of 29-81 ms
hit 11 of 54 rows:

- seed 14: forest 1.5x (49) and 2x (81), nearcliff 1.5x (55) and 2x (36),
  mixed 1.5x (62) and 2x (39)
- seed 12: settlement 1x (52) and 2x (65), forest 2x (71), nearcliff 2x (48)
- seed 3: settlement 2x (29)

Spikes appear at 1x too and do not rise steadily with density, but 7 of the 11
fall in 2x rows, so dense views are more prone to them. Treat them as GPU
memory or shadow-map pressure until a GPU profile shows otherwise. Means are
unreliable here. Use the median or minimum of repeated rounds, or alternate
densities within one editor, before gating on GPU wait. Outside the spikes, GPU
wait grows only 0-25% from 1x to 2x (canyon 5.5 to 5.8, far 5.7 to 6.1, mixed
6.4 to 7.7).

The spikes came from outside the game. A ComfyUI job held the GPU at 93-100%
and 15 of 16 GB VRAM while these rows ran. On an idle GPU, seed 3 settlement 2x
gives 9.8-9.9 ms GPU wait in every round, against 48-65 ms under contention,
and 1x gives 7.4-7.5 ms.
Check `nvidia-smi` for other GPU processes before trusting GPU wait.

Seed 3 settlement 2x on an idle GPU, GPU wait with each layer on and off
(`STABBY_STALL_PROBES`, `GameCapture.SettlementStall.cs`):

| layer off | GPU wait on | GPU wait off |
|---|---|---|
| all objects | 10.4 | 0.5 |
| foliage | 10.4 | 4.3 |
| shadows | 10.5 | 8.3 |
| terrain | 10.5 | 7.9 |
| leaf cards | 10.4 | 8.4 |
| cast-all shadows | 10.5 | 9.6 |
| bark | 10.4 | 9.8 |
| foliage shadows | 10.5 | 9.8 |
| post, point lights | 10.5 | 10.5 |

## Bottlenecks ranked by measured growth, 1x to 2x

1. **GPU stalls in dense views.** Forest, nearcliff and settlement go from
   7-13 ms to 29-81 ms in 7 of 18 rows at 2x. This is the largest absolute
   cost, but it is intermittent.
2. **Shadow EG instances: 2.34x** (+32k, up to +47k in canyon). This is the
   largest instance term: at 2x, shadow passes draw 55-99% of instances.
3. **LodJob: 2.11x**, from 0.56 to 1.19 ms of CPU job time (up to 1.36 ms in
   mixed). It is linear in entities at about 3.2 ns each, whatever the view.
4. **EG instances: 1.95x** (+41k) and **EG upload peak: 1.89x** (+3.2 MB).
5. **Object entities and EG chunks: 2.0x** (+180k entities, +4.9k chunks).
6. **Submit: 1.23x**, +0.77 ms on the main thread (canyon 1.34x).
7. **Memory: +5%**, about +450 MB across native, managed and gfx.
8. **LoadChunks:** flat at 0.2 ms. It does not depend on density, but it is a
   fixed cost every frame.

## Improvements (priority order)

| # | change | audit ref | expected win | risk |
|---|---|---|---|---|
| 1 | Tighten per-kind shadow screen-size thresholds so fine kinds stop casting beyond the near cascade (rule 12 `Detail` shadow answer, `content/objects.json`) | not in audit; the shadow columns show it | at least 30-50% of shadow instances, which are 55-99% of EG instances; likely also the dense-view stalls | low (content tuning; check shots) |
| 2 | Make LodJob an IJobChunk that skips whole chunks by bounds and screen size, and write `ObjectLod` only when it changes | ObjectView.cs:1284-1347, system :1265 | LodJob 1.2 ms to well under 0.5 ms at 2x; fewer EG chunk re-uploads (change version bumps every frame) | medium |
| 3 | Move the per-def LOD constants out of `ObjectLod` into a def-indexed table | ObjectView.cs:33-39, Detail.cs:260-263 | about 70 B per entity (about 25 MB at 2x); less LodJob bandwidth | low |
| 4 | Use per-tile GPU instance buffers (BRG or indirect draw, like grass) for fine kinds and static foliage | spawn ObjectView.cs:1039, despawn :971, SpawnBudget :61 | removes most of the 180-360k entities and EG chunks; lower submit and upload peak | high, size L |
| 5 | Replace the LoadChunks full scan with a candidate ring and a single pick pass | ObjectView.cs:875-915, Collectors :165 | 0.2 ms to about 0.02 ms per frame | low, size S |
| 6 | Evict PackedObjects, ObjectColumns instance lists and ReachTables beyond reach | Objects.cs:23-75 and 360-385, ObjectColumns.cs:593, ObjectChunks.cs:357-388 | 100-200 MB; makes resident chunks a real axis | low-medium |
| 7 | Small fixes: skip the empty temporary ECB, fix the O(n^2) `want.Contains`, pool the per-collect NativeArrays, batch light entities | ObjectInteract.cs:123/146/321/352, ObjectChunks.cs:379-384, ObjectView.cs:743-765 and 805-808/860-869 | spikes and garbage, each under 0.1 ms | low |
| 8 | Bench fixes: repeat or alternate densities for GPU wait; replace the dead `UnityStats` columns with ProfilerRecorder counters; record recollects per view; reduce to the 2 shadow columns on reruns | GameCapture.DensityBench.cs | gates can be trusted | low |

## Proposed budgets

These are ceilings at about 1.15-1.2x the measured value. Use the median of 3
seeds; for GPU wait, use the median of at least 3 repeated rounds per row,
because a single spike fails a single-round gate.

| view | submit ms 1x / 1.5x | gpu wait ms 1x / 1.5x | EG instances 1x / 1.5x | shadow instances 1x / 1.5x |
|---|---|---|---|---|
| forest | 3.9 / 4.9 | 11 / 12 | 53k / 83k | 25k / 38k |
| settlement | 4.4 / 4.8 | 15 / 19 | 61k / 91k | 36k / 54k |
| canyon | 3.3 / 3.9 | 6.6 / 6.8 | 46k / 69k | 39k / 58k |
| nearcliff | 3.9 / 4.3 | 8.9 / 9.2 | 46k / 68k | 28k / 42k |
| mixed | 5.0 / 5.2 | 7.7 / 9.0 | 52k / 77k | 19k / 28k |
| far | 3.7 / 4.5 | 6.9 / 8.4 | 44k / 65k | 25k / 37k |

Global limits, 1x / 1.5x:

- object entities ≤ 215k / 325k
- LodJob ≤ 0.8 / 1.2 ms
- LoadChunks ≤ 0.3 / 0.3 ms
- native ≤ 6.2 / 6.4 GB
- playable ≤ 4.5 / 4.5 s

## Budgets and density-check

`tools/perf/density-budgets.txt` turns the seed 3 numbers into gates. Every
new feature runs the check, so its incremental cost shows against these gates:

```
bash tools/scripts/density-check.sh            # bake if missing, capture 1x and 2x, compare
bash tools/scripts/density-check.sh --compare-only out/perf/density.csv
```

The check needs at least 10 GB free and at most 2 other batch editors. Rows go
to `out/perf/density-check/density.csv`, with the poses of
`tools/perf/density-poses-seed3.txt`. It prints one table and exits 1 only on a
count or ratio breach.

| line | meaning | how the limit was set |
|---|---|---|
| `count <seed> <view> <metric> <max>` | 1x ceiling per view; `*` means every view | seed 3 1x value times 1.10 for entities and resident objects, 1.15 for EG chunks, 1.20 for EG instances, 1.25 for shadow instances and batches, 1.35 for draw commands (noisiest) |
| `count 3 * ...` | placed objects, object chunks, native/managed/gfx MB | placed +2%, chunks exact (whole map), native/gfx about 1.12x the worst view; managed 1.15x the worst live run (the heap ran 1259-1307 MB in the bench editor and 1468-1514 MB in a freshly imported one) |
| `ratio <metric> <max>` | mean per-view 2x/1x growth | linear counts 2.05-2.1 (measured 1.96-2.0); shadow instances 2.34 (doc figure); draw commands 1.25 (measured 1.12-1.15); batches 1.4 (1.27); memory 1.15 (1.04-1.08) |
| `time <density> <metric> <max>` | max over views; warns only | about 1.25-2x the measured worst view, because one-round timings spike |
| `engine <metric> <min> <max>` | read by `DensityBudgetTests` | placed objects per hectare on the default world, every second chunk, at 1x and 2x |

`DensityBudgetTests` checks the same scaling without Unity. On seed 14 at 256,
1x places 23.9 objects/ha and 2x places 47.5. Scatter grows 1.99x, while
structures and edit boulders move under 2%. Structures shift slightly
because sites draw on the same placement (756 vs 752).

Batch mode cannot measure triangles: `UnityStats` and the `Triangles Count` profiler recorder both read 0 there.

First live run (seed 3, this branch): 0 count or ratio breaches after the managed limit was set as above; one timing warning, a single 172 ms gpu-wait spike at 1x (limit 20).

## Seed 3 at 1x, 2026-12-23

Median of three runs at GeneratorVersion 497. These nine views now stand where
a rule puts them, so this is a new measurement at new places. The old value is
in brackets: the count behind the ceiling, from 2026-12-03 in the first five
rows and from 2026-12-04 in the last four.

| view | resident objects | object entities | ECS entities | EG chunks | EG instances | shadow instances | EG draws | shadow draws | batches |
|---|---|---|---|---|---|---|---|---|---|
| forest | 464,718 (384k) | 1,545 (168k) | 3,048 (170k) | 54 (4.95k) | 1,147 (45.9k) | 698 (20.5k) | 709 (4.09k) | 360 (1.99k) | 15 (201) |
| settlement | 434,556 (370k) | 945 (206k) | 2,576 (207k) | 78 (6.11k) | 995 (42.8k) | 440 (21.0k) | 751 (4.27k) | 267 (2.16k) | 17 (215) |
| canyon | 445,201 (375k) | 177 (176k) | 2,194 (178k) | 44 (4.87k) | 709 (37.5k) | 422 (16.9k) | 529 (4.14k) | 257 (1.96k) | 13 (225) |
| nearcliff | 438,272 (372k) | 406 (178k) | 2,421 (180k) | 48 (5.11k) | 1,051 (12.3k) | 581 (6.34k) | 705 (2.55k) | 309 (1.36k) | 15 (224) |
| far | 436,336 (378k) | 187 (168k) | 2,204 (170k) | 42 (4.72k) | 828 (37.0k) | 395 (16.6k) | 678 (4.26k) | 245 (2.01k) | 13 (226) |
| town | 504,301 (410k) | 1,074 (416) | 3,089 (1.78k) | 120 (40) | 1,330 (810) | 540 (481) | 878 (594) | 316 (296) | 19 (10) |
| cityhigh | 532,326 (411k) | 1,091 (447) | 3,108 (1.93k) | 62 (44) | 1,503 (871) | 906 (466) | 1,137 (706) | 589 (326) | 20 (12) |
| landscape | 532,550 (413k) | 1,181 (433) | 3,196 (1.92k) | 62 (44) | 1,545 (896) | 1,054 (435) | 1,090 (725) | 665 (303) | 15 (10) |
| landscapehigh | 532,550 (413k) | 1,181 (433) | 3,196 (1.92k) | 62 (44) | 1,574 (880) | 1,050 (424) | 1,123 (721) | 668 (301) | 15 (10) |

In the first five rows only the resident objects compare with the old value:
static objects became GPU instances later on 2026-12-03 and are no longer
entities. mixed, foresthigh and river are pinned and keep their old values.

The ceilings in `density-budgets.txt` are unchanged. 50 of the 108 per-view
count lines are over them, `resident_objects` in all 12 views. Whether to raise
them is still open.
