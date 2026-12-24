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
- `-stabby-off detail,relief,foliage,clouds,water,strata,grass` (STABBY_OFF): turns layers off, several at once when listed (`-stabby-off detail,foliage`). detail is terrain, object and grass surface detail; relief is terrain parallax and relief; strata is cliff wall strata.
- `-stabby-report 10` (STABBY_REPORT): off by default, play builds only. After world ready it writes the status lines to the player log every 10 s. The line `shader programs created` gives the number made while loading and since world ready, and names every shader the loading screen missed. The second number should stay 0.
- `-stabby-listen local` (STABBY_LISTEN): the host listens on this PC only, so a test run gives Windows no reason for a firewall question. Without it players on the local network can join. A development build also opens the Unity profiler's port, which this does not cover.
- Record one PresentMon sample per switch at the same pose, so the difference from the default run is that layer's cost.

## Frame budget in the editor
`STABBY_CAPTURE_ONLY=framebudget` draws each pose with one layer on and off in turns and writes the differences to `out/unity/game/stats.txt`.
- `STABBY_BUDGET_LAYERS=terrain,detail,foliage,detailfoliage`: only these layers. `detailfoliage` turns surface detail and foliage off together. With only foliage off, the ground behind it is shaded in full instead, so the two single savings add up to less than this one (spawn: 2.25 and 1.08 ms, together 4.90). `lookup` turns off only the search for the ground under a pixel.
- `STABBY_BUDGET_LINES=1080`: picture height. `STABBY_BUDGET_POSES=<file>`: poses in the format of tools/perf/density-poses-seed3.txt ("Pose files" in density-baseline.md); a height of `ground+3` stands 3 m above the ground.
- `STABBY_TM_PROBE=<sum of bits>`: keeps parts of the ground shader off for the whole run. The bits are in docs/design/terrain-colour.md.

## 3. Traversal hitches
- One 3 to 5 minute run across the map at sprint (towns, forest, cliffs, rivers). Record with PresentMon and list every frame over 33 ms with where it happened (rough position or landmark). Note whether hitches come when new terrain or towns stream in.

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
