---
name: lane
description: How a Stabby lane agent works a card cheaply - ids, checks, shots and hand-back. Use at the start of every lane card.
---

# Working a lane card

1. `bash tools/scripts/next-ids.sh` for the next GeneratorVersion, capture
   phase, object shape, feature edit shape and discovery kind. Use the ids your
   card names if it names them.
2. Keep context small: few large tool calls, grep big files instead of reading
   them whole, no Monitor or poll loops. Run anything over a minute in the
   background and wait for its completion notice.
3. While iterating, run only the tests you touch with
   `bash tools/scripts/slot.sh dotnet test -c Release --filter <Class>` (no sweeps, no Unity);
   the test assembly exits at once without a slot (STABBY_SLOT, set by slot.sh and check.sh).
   Run `bash tools/scripts/check.sh [filter]` once before hand-back, and
   again only after merging main or a review change: build, filtered
   tests, sweeps, Unity compile, LF, comment count. A lane check sweeps two
   worlds (the default seed at 256 and 512) with only the check groups your
   diff maps to; the 6+2 sweep runs at merge and 25+5 in the daily. Phases run in parallel
   and the ones your diff cannot affect are skipped; check and slot.sh jobs share the machine as free memory
   and cores allow, by the recorded peak, run time and cores of the same command. Waiting jobs start in the order they came
   (a --merge check goes first, and a later job passes only when that delays no older one; the wait names each holder's tree,
   mode, pid and age every 5 min), so start a job once and leave it: started again, it joins the end.
   A holder whose job died, whose heartbeat stops for 3 min or that shows no progress (CPU time, or test, sweep and Unity logs growing) for 15 min loses
   its slot. A job that grows far past its own memory record is stopped as `runaway`; report it, don't restart it (if it honestly grew, the supervisor
  says so and docs/testing.md has the way through). Every run is logged with its wait in stabby-checks.csv, and slot takes, frees and cuts in
   stabby-slot.log, beside the git dir). WIP commits need no check. Optionally,
   before hand-back, `check.sh "" --full` on the merged-up branch records the tree,
   so merge.sh skips its rerun. It finds the user-profile .NET SDK itself (or set DOTNET_HOME).
   Run every other heavy command (CLI sweeps, out/*.sh sheet scripts, batch Unity
   runs and captures) through `bash tools/scripts/slot.sh <cmd...>` so they take a check slot.
   Frame time and GPU timing run under `slot.sh --alone=frame` or `--alone=gpu`, which waits until nothing else holds a slot
   and holds every later job back, so build and warm up first and keep it to the timing itself: at most 5 minutes a job, with
   the fewest routes, poses or speeds that answer the question. Ask the supervisor before a longer one.
   Captures, tests and .NET timings use plain `slot.sh`; for a .NET timing compare the CPU time of both versions in one job.
4. Shots: capture once on final code (the project runs D3D11 only; d3d12
   fence timeouts crashed captures), view each at <= 1280 px, once. Kill a hung or
   crashed capture editor by its PID.
5. Commit resumable WIP, push the branch, then hand back with: what changed,
   check.sh summary lines, sweep numbers, GeneratorVersion, shot paths, open
   issues. No narration.

## Clean up as you go

Before the final hand-back, delete what you made and no longer need: old
shots, maps, builds and scratch files, and stop every process and window
you started. Commit or name in the hand-back anything that must outlive the
worktree: once the branch merges the supervisor removes the tree with
everything in it (`tools/scripts/tidy.sh`), Unity's uncommitted rewrites
included.

## Time budgets

New tests and checks fit `tools/scripts/time-budget.txt` (CLAUDE.md rule 14;
the tests skill has the format). If check.sh prints a SLOW line for your
change, speed it up or raise the budget with the reason in the commit message,
and name the line in the hand-back. A check passes or fails by test results
only: SLOW lines never rerun a test or block a merge; only a hang (no test,
sweep or Unity log output for 15 min) fails it.

Hand-back reports are at most 6 lines: branch head, check result, key numbers, shot paths. Longer detail goes in out/report.md in the worktree; give its path.
