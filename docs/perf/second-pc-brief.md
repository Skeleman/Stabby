# Second PC brief: profiling and LAN test

You are profiling Stabby, a Unity 6 ECS game (repo Skeleman/Stabby, private; Zach will give you access). Goal: understand load times and frame times on this machine, and test LAN multiplayer against Zach's main PC. Report numbers, not opinions. Do not change game code; if you find a bug, describe it with the steps to reproduce.

## Setup
1. Clone Skeleman/Stabby (enable `git config core.longpaths true` first on Windows).
2. Install Unity 6000.5.8f1 (Unity Hub, Windows Build Support included) and .NET SDK 10.0.404 (global.json pins it, latestPatch).
3. Install Git Bash and PresentMon (Intel's frame-time capture tool). Ask Zach before installing anything else or changing system settings.
4. Read README, CLAUDE.md and docs/perf/density-baseline.md. Don't read large files whole; grep and read ranges.

## Build
- Run `STABBY_DEV=1 bash tools/scripts/play-build.sh` (a Development build the Profiler can attach to; add STABBY_PROFILER_CONNECT=1 to make the build connect to the Profiler at launch, otherwise it starts without waiting).
- It builds the .NET world code, bakes seed 3 at 2048 into play/out/maps, and builds play/game/Stabby.exe. Graphics API is D3D11 only.
- Record how long the bake step and the Unity build step each take.

## 1. Load times
- 3 cold launches (after a reboot, or after the first launch of the day) and 3 warm launches of play/game/Stabby.exe.
- For each: time from double-click to first frame, and to playable (player can move, terrain around the player is loaded). Use a stopwatch or the player log timestamps (%USERPROFILE%\AppData\LocalLow\DefaultCompany\Stabby\Player.log).
- Reference on Zach's PC: about 4.5 s to playable.

## 2. Frame times
- Run at 1080p and at native resolution, default quality.
- Fly the density poses listed in tools/perf/density-poses-seed3.txt (F7 steps through them). At each pose hold still 10 s and record with PresentMon: average frame time, 1% low, 0.1% low.
- With the dev build, attach the Unity Profiler (Editor > Window > Analysis > Profiler, connect to the player) at the two heaviest poses. Note main thread, render thread and GPU times, and the top 5 CPU markers.
- Reference on Zach's PC: GPU-bound, CPU render 2.6 to 4 ms, terrain pixel shading 60 to 80% of the frame, 2160p about 18 to 19.5 ms.

## Runtime switches
Pass these to play/game/Stabby.exe to split the GPU cost; each also reads the env var in brackets.
- `-stabby-quality low|standard|high` (STABBY_QUALITY): the quality tier. Default high. low scales detail thresholds by 0.6, renders at 0.75 scale with FSR upscaling and halves the sun shadowmap. Terrain surface octaves fade at the high pixel threshold times high scale over tier scale (standard 2x, low 3.3x).
- `-stabby-render-scale 0.5` (STABBY_RENDER_SCALE): URP render scale 0.25 to 2, overriding the tier; below 1 it upscales with FSR.
- `-stabby-shadows off` (STABBY_SHADOWS): no sun shadows and no terrain casters.
- `-stabby-vsync 0` (STABBY_VSYNC): waits for no screen refresh (0) or for 1 to 4 of them. Without it frame times snap to steps of the refresh rate. The log's `Display` line shows the screen mode, refresh rate, vsync, quality and render scale in force.
- `-stabby-off detail,relief,foliage,clouds,water,strata,grass,objects,casttier,castreach,priming,objectsfirst,farlamps` (STABBY_OFF): turns layers off, several at once when listed (`-stabby-off detail,foliage`). detail is terrain, object and grass surface detail; relief is terrain parallax and relief; strata is cliff wall strata; objects is every tree, plant, rock and building, in view and in shadow, and they still load and are culled; casttier lets every sun cascade draw the camera's mesh tier; castreach draws every caster in every cascade its shadow could touch. farlamps drops the light of lamps past the real light budget.
- `-stabby-ground off|on|all` (STABBY_GROUND): how the ground is shaded. `on` is the default: a piece of ground whose triangles are larger than `groundOncePixels` (content/objects.json) on screen is shaded as it is drawn, every smaller piece once per pixel in one full-screen pass. `all` sends every piece through that pass, `off` none. The log's `Display` line names the mode (`ground Split`, `All` or `Off`).
- `-stabby-off priming` skips the depth prepass, so the ground is shaded once for each surface drawn over it. The full-screen ground pass needs the prepass and stops with it.
- `-stabby-off objectsfirst` draws rocks, buildings and other solid objects after the ground instead of among it, in the depth prepass too.
- `-stabby-hide-kinds hot-spring,geyser` (STABBY_HIDE_KINDS): leaves out these object kinds, by their id in content/objects.json, in view and in shadow. They still load and are culled. The steam of a spring is water and stays. The log names any kind it does not know.
- `-stabby-pass-times 1` (STABBY_PASS_TIMES): development builds only (`STABBY_DEV=1`). Once a second the log gives the GPU time of each render pass, the mean of up to 64 frames. Passes under 0.05 ms are left out, and an outer pass includes its inner ones. It turns the profiler on, so compare frame times only between runs that have it.
- `-stabby-report 10` (STABBY_REPORT): off by default, play builds only. After world ready it writes the status lines to the player log every 10 s. The line `shader programs created` gives the number made while loading and since world ready, and names every shader the loading screen missed. The second number should stay 0.
- `-stabby-listen local` (STABBY_LISTEN): the host listens on this PC only, so a test run gives Windows no reason for a firewall question. Without it players on the local network can join. A development build also opens the Unity profiler's port, which this does not cover.
- `-stabby-workers 6,lowest` (STABBY_WORKERS): how many threads the game starts for its background work (0 to 64) and their priority (`lowest`, `belownormal` or `normal`); either part may be left out. Default: logical cores minus 2, at least 1, at `normal`. The count is what leaves the main and the graphics thread their cores. Below `normal` another busy program can keep a worker off every core, and the next garbage collection stops the game until that worker has run again. 0 hands the work to the .NET pool instead. Development builds report twice in the player log, at world ready (`workers while loading:`) and 20 s later (`workers in the 20 s after ready:`): thread seconds (time spent inside the work, a thread waiting for a core included), most threads at once, most .NET pool threads busy, the number of frames with their average, how many took over 33 ms and the longest, then one line per kind of work with its thread seconds, runs, pieces and waits. Beside them and then every 20 s of play a `frame split` line gives main thread, render thread and GPU time, average and worst: the largest of the three limits the frame rate. It counts the frames that came without a GPU time and leaves them out of the GPU average.
- `-stabby-off` also takes terrain, terrainflat, terraincast, impostors, impearly, wind, limb, foliageshadow, shadowclip, smallshadow, bark, moss, lichen, leafdetail, leafcards and deckfog.
- `-stabby-bench views.json` (STABBY_BENCH): development builds only. Shows every view of the file in turn, waits until its ground and objects are there, measures it, writes one line per view and repeat to a CSV and quits. `-stabby-bench-out times.csv` (STABBY_BENCH_OUT) names the CSV; without it the file goes beside the player log. Example file: `docs/perf/bench-views.json`. The clock, the weather and the hour are pinned and vsync is off unless `-stabby-vsync` is given.
- Fields of the bench file: `warmUpSeconds` (3), `settleSeconds` (60, the longest wait for a view), `loadSeconds` (300, the longest wait for the world), `frames` (300), `repeats` (1) and `views`. A view has a `name`, either `eye` and `lookAt` ([x, y, z]) or `walk` ([x, z]) with `heading`, `down` and `up` (metres above the ground, 1.6), and may have `hour` (12), `moon` (0.5 is full), `off` (layers as in `-stabby-off`, except objectsfirst) and `keywords`.
- Bench exit codes: 0 done, 2 a mistake in the file, 3 the world did not load, 4 an error during the run. The player log says why. A view that never settles is measured too and has `settled` 0. Pass times, triangles and draws come from a second block of frames, because the profiler slows the frame.
- `STABBY_CAPTURE_ONLY=bench STABBY_BENCH=views.json` runs the same list in the editor. In batch mode it renders into a 1920x1080 picture and has no whole-frame GPU time, so use it to see that a file works.
- Trial shader keywords: name them `STABBY_TRIAL_...` in a `#pragma multi_compile_local_fragment _ STABBY_TRIAL_...` line and list the wanted ones when building: `STABBY_DEV=1 STABBY_TRIALS=STABBY_TRIAL_A bash tools/scripts/play-build.sh`. Every other build strips them. Each kept keyword doubles the fragment variants of its shader, and a build with trials, or the first after one, does not use the build cache.
- Record one PresentMon sample per switch at the same pose, so the difference from the default run is that layer's cost.

## Frame budget in the editor
`STABBY_CAPTURE_ONLY=framebudget` draws each pose with one layer on and off in turns and writes the differences to `out/unity/game/stats.txt`.
- `STABBY_BUDGET_LAYERS=terrain,detail,foliage,detailfoliage`: only these layers. `detailfoliage` turns surface detail and foliage off together. With only foliage off, the ground behind it is shaded in full instead, so the two single savings add up to less than this one (spawn: 2.25 and 1.08 ms, together 4.90). `lookup` turns off only the search for the ground under a pixel.
- `STABBY_BUDGET_LINES=1080`: picture height. `STABBY_BUDGET_POSES=<file>`: poses in the format of tools/perf/density-poses-seed3.txt ("Pose files" in density-baseline.md); a height of `ground+3` stands 3 m above the ground.
- `STABBY_BUDGET_QUADS=5.4,10.8,21.6@2160`: draws every pose of `STABBY_BUDGET_POSES` once per entry, with the ground mesh built for triangles of that many pixels (`quadPixels` in content/objects.json) and, after `@`, another picture height.
- `STABBY_BUDGET_GPU=1`: every row also gives the GPU time of the opaque and the depth pass with and without the layer. The row `priming` runs only when named and turns off the depth pass that lets the ground shader skip hidden pixels. `split` and `once` also run only when named: `split` compares the ground mode of the run with `off`, `once` compares it with `all` ("without" is the run in mode `all`).
- `STABBY_BUDGET_BLOCKS=1`: counts how often the GPU shades a ground pixel with `STABBY_GROUND=off`, which is more than once where small triangles share a block of 2x2 pixels. `dump` also writes, next to the pictures, the triangle, mesh level, slant and place of the ground at every pixel (`BlockPixel` in Editor/TerrainBlocks.shader).
- `STABBY_TM_PROBE=<sum of bits>`: keeps parts of the ground shader off for the whole run. The bits are in docs/design/terrain-colour.md.

## 3. Traversal hitches
- One 3 to 5 minute run across the map at sprint (towns, forest, cliffs, rivers). Record with PresentMon and list every frame over 33 ms with where it happened (rough position or landmark). Note whether hitches come when new terrain or towns stream in.
- To see what the main thread waited for in a long frame (`Hitch` in the player log), start `dotnet run --no-build -c Release --project tools/Stabby.Cli -- thread-trace --log <file> --minutes 5` first, then the game with `-logFile <file>` (the same full path for both). For each frame of 0.5 s or more it prints how long the main thread was suspended (a garbage collection), waited for a lock or a handle (waiting for the graphics thread counts as one), or was ready without a core, and which threads had no core meanwhile. A worker that gets a core after 4 to 5 s without one was rescued by Windows (`priority 15`, which can fall between two samples). `gc 0` in the `Hitch` line does not rule out a collection: one that gives up is not counted.

## 4. LAN multiplayer
- Follow README "Two machines on a LAN".
- Both PCs on the same build (same commit) and the same baked map.
- Zach's PC hosts by launching normally. This PC joins with `STABBY_JOIN=<host LAN ip>` (port 7979 by default, `STABBY_PORT` overrides).
- Windows Firewall must allow UDP 7979 inbound on the host (the README gives the command). Zach adds it on his PC; don't change firewall settings yourself.
- Check: join time to playable; terrain, objects and both players match on both screens; moving, sprinting and jumping look smooth on the other screen; anything that differs or snaps (desync).
- Repeat the frame-time sample at one pose while joined, to see the client cost.

## Report
- Hardware: CPU, GPU, RAM, storage type, driver version, Windows build, display resolution and refresh rate.
- A table per section above, with the reference numbers next to yours.
- Commit hash you built.
- Any errors from Player.log (grep "Exception" and "Burst error").
- Keep it under one page. Send it to Zach.

Rules: never stop a process you didn't start; close Unity with File > Exit. No secrets or personal paths in anything you commit (ideally commit nothing).
