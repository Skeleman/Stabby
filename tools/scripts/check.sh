#!/usr/bin/env bash
# Lane check: one call, summary lines only. Usage: check.sh [test-filter] [--no-unity] [--full|--merge]
# Build, then tests, sweeps and the Unity compile at once; phases the diff cannot affect are skipped
# (--full forces all; --merge forces build and Unity, all tests and sweeps only when the diff can change generation). Sweeps run 6 seeds
# at 256 and 2 at 512 ending at TestWorlds.DefaultSeed (STABBY_SEEDS="25 5" overrides; daily.sh uses it).
# Tests run in full when the diff touches src/, tests/ or content/, else follow tools/scripts/test-impact.txt; Category=Sweep tests skip
# when sweeps run. Time budgets (budget.sh) warn; only a runaway fails. Two checks run at once from different trees; the second
# waits until STABBY_CHECK_MIN_FREE_GB (default 12) of RAM is free. A --merge check runs alone once started (a check beside it
# costs it 85 to 140-160 s) and a waiting --merge check goes before waiting lane checks.
# A dead owner's recorded child processes (lock/pids) are stopped before its lock is taken over.
# Exit 1 if anything fails. Logs in out/check/.
# Without --full, sweeps run only the check groups tools/scripts/sweep-impact.txt maps the diff to.
. "$(dirname "$0")/env.sh"; cd "$ROOT"; mkdir -p out/check
args=" $* "; full=0; [[ "$args" == *" --full "* ]] && full=1
merge=0; [[ "$args" == *" --merge "* ]] && merge=1
[ $merge = 1 ] && export STABBY_WORLD_CACHE=${STABBY_WORLD_CACHE:-read}
nounity=0; [[ "$args" == *" --no-unity "* ]] && nounity=1
say() { echo "$*"; }
common="$(cd "$(git rev-parse --git-common-dir)" && pwd)"; passes="$common/stabby-check-pass"
t_wait=$SECONDS; told=0; failed=""
mode=scoped; [ $merge = 1 ] && mode=merge; [ $full = 1 ] && mode=full
row() { echo "$(date '+%F %T'),$(git branch --show-current),$mode,${gen:-0},$1,$2,$3,${failed# }" >> "$common/stabby-checks.csv"; }
procs() {
  STABBY_ROOT="$(cygpath -w "$2")" STABBY_ARG="$3" powershell -NoProfile -NonInteractive -EncodedCommand "$(printf '%s' "$1" | iconv -f UTF-8 -t UTF-16LE | base64 -w0)" 2> /dev/null | tr -d '\r'
}
ps_ours='function Ours($p, $re) { $p -and $p.Name -match $re -and $p.CommandLine -and $p.CommandLine.Replace("/", "\").ToLower().Contains($env:STABBY_ROOT.ToLower() + "\") }
$re = "^(Stabby\.Cli|testhost|dotnet|Unity)\.exe$"'
ps_reap="$ps_ours"'
foreach ($l in Get-Content $env:STABBY_ARG) { $id, $name = $l -split " "
  $p = Get-CimInstance Win32_Process -Filter ("ProcessId=" + $id)
  if ((Ours $p $re) -and $p.Name -eq $name) { Stop-Process -Id $id -Force; $name + " " + $id } }'
ps_record="$ps_ours"'
$all = Get-CimInstance Win32_Process -Property ProcessId,ParentProcessId,Name,CommandLine; $todo = @([int]$env:STABBY_ARG); $seen = @{}
while ($todo.Count) { $next = @(); foreach ($p in $all) { if ($todo -contains $p.ParentProcessId -and -not $seen[$p.ProcessId]) {
  $seen[$p.ProcessId] = 1; $next += $p.ProcessId; if (Ours $p $re) { [string]$p.ProcessId + " " + $p.Name } } }; $todo = $next }'
reap() {
  [ -s "$1/pids" ] || return 0
  local gone; gone=$(procs "$ps_reap" "$2" "$(cygpath -w "$1/pids")" | paste -sd, - | sed 's/,/, /g')
  [ -n "$gone" ] && say "lock: stopped orphans of the dead check in $2: $gone"
  return 0
}
record() {
  local me sl=""; me=$(cat /proc/$$/winpid); trap 'kill $sl 2> /dev/null; exit 0' TERM
  while [ -d "$lock" ] && kill -0 $$ 2> /dev/null; do
    procs "$ps_record" "$ROOT" "$me" | cat - "$lock/pids" 2> /dev/null | grep . | sort -u > "$lock/pids.new" && mv "$lock/pids.new" "$lock/pids" 2> /dev/null
    sleep 15 & sl=$!; wait $sl
  done
}
free_gb() { awk '/^MemFree/ { f = int($2 / 1048576) } END { print f + 0 }' /proc/meminfo; }
held() {
  local opid="" ostart="" otree="" omode=""; read -r opid ostart otree omode < "$1/owner" 2> /dev/null
  [ -z "$ostart" ] && [ -n "$(find "$1" -maxdepth 0 -mmin +2 2> /dev/null)" ] && { rm -rf "$1"; return 1; }
  if [ -n "$ostart" ] && ! kill -0 "$opid" 2> /dev/null; then reap "$1" "$otree"; rm -rf "$1"; return 1; fi
  if [ -n "$ostart" ] && [ $(( $(date +%s) - ostart )) -gt 7200 ]; then rm -rf "$1"; return 1; fi
  owners+=" ${otree:-another-tree}"; [ "$omode" = merge ] && mheld+=" $otree"
}
mwait="$common/stabby-check.merge-wait"
rm_mwait() { local wpid=""; read -r wpid _ 2> /dev/null < "$mwait"; [ "$wpid" = $$ ] && rm -f "$mwait"; return 0; }
waiting_merge() {
  local wpid="" wtree=""; read -r wpid wtree 2> /dev/null < "$mwait"
  [ -n "$wpid" ] && [ "$wpid" != $$ ] && kill -0 "$wpid" 2> /dev/null && echo "$wtree"
}
slots=("$common/stabby-check.lock" "$common/stabby-check.lock2"); minfree=${STABBY_CHECK_MIN_FREE_GB:-12}; lock=""; why=""
while :; do
  owners=""; mheld=""; wm=""; [ $merge = 0 ] && wm=$(waiting_merge)
  for s in "${slots[@]}"; do [ -d "$s" ] && held "$s"; done
  if [[ "$owners " == *" $ROOT "* ]]; then why="for the check in this tree"
  elif [ -n "$mheld" ]; then why="for the merge check in$mheld, which runs alone"
  elif [ -n "$wm" ]; then why="for the merge check waiting in $wm"
  elif mkdir "${slots[0]}" 2> /dev/null; then lock=${slots[0]}; break
  elif [ "$(free_gb)" -lt "$minfree" ]; then why="for $minfree GB free to run beside the check in${owners}"
  elif mkdir "${slots[1]}" 2> /dev/null; then lock=${slots[1]}; break
  else why="for the checks in${owners}"; fi
  [ $merge = 1 ] && [ -z "$(waiting_merge)" ] && echo "$$ $ROOT" > "$mwait"
  [ $told = 0 ] && { say "lock: waiting $why"; told=1; }
  [ $((SECONDS - t_wait)) -ge 5400 ] && { say "lock: gave up after 90 min"; failed=lock; row $((SECONDS - t_wait)) 0 1; rm_mwait; exit 1; }
  sleep 5
done
rm_mwait
echo "$$ $(date +%s) $ROOT $mode" > "$lock/owner"; record > /dev/null 2>&1 & recorder=$!
trap 'kill $recorder 2> /dev/null; rm -rf "$lock" out/check/busy' EXIT; trap 'exit 130' INT TERM
[ $told = 1 ] && say "lock: waited $((SECONDS - t_wait)) s"
t0=$SECONDS
base=$(git merge-base HEAD origin/main)
changed=$({ git diff --name-only "$base"; git ls-files --others --exclude-standard; } | sort -u)
has() { grep -q -E "$1" <<< "$changed"; }
gen=0; game=0; unity=0
if [ $full = 1 ] || has '^(Directory\.Build\.[a-z]+|[^/]+\.sln[x]?|global\.json|NuGet\.config|\.editorconfig|tools/scripts/(check|env)\.sh$)'; then gen=1; game=1; unity=1
elif [ $merge = 1 ]; then game=1; unity=1; has '^(src/|content/|tools/Stabby\.Cli/)' && gen=1
else
  has '^(src/|content/|tools/Stabby\.Cli/)' && gen=1
  has '^(unity/|tools/Stabby\.Lint/|lint-allow\.txt)' && game=1
  has '^(unity/(Packages|ProjectSettings)/|(unity|src/Stabby\.(World|Content))/.*\.(cs|asmdef|asmref|rsp|dll)(\.meta)?$|src/Stabby\.(World|Content)/package\.json$)' && unity=1
fi
[ $nounity = 1 ] && unity=0
sweep_groups() {
  local f pat sel hit groups=core
  while read -r f; do
    [[ "$f" =~ ^(src/|content/|tools/Stabby\.Cli/) ]] || continue
    hit=0
    while read -r pat sel; do
      [ -n "$pat" ] && [[ "$f" == $pat ]] || continue
      hit=1; [ "$sel" = all ] && { echo all; return; }
      groups="$groups,$sel"
    done < tools/scripts/sweep-impact.txt
    [ $hit = 0 ] && { echo all; return; }
  done <<< "$changed"
  tr ',' '\n' <<< "$groups" | sort -u | paste -sd, -
}
sg=all
[ $full = 0 ] && ! has '^(Directory\.Build\.[a-z]+|[^/]+\.sln[x]?|global\.json|NuGet\.config|\.editorconfig|tools/scripts/(check|env)\.sh$)' && sg=$(sweep_groups)
impact() {
  local f g line hit fb="" out="" globs map=tools/scripts/test-impact.txt
  while IFS= read -r line; do [ "${line%% -> *}" = fallback ] && fb="${line#* -> }"; done < $map
  while IFS= read -r f; do
    [ -z "$f" ] && continue; hit=0; f=${f%.meta}
    [[ $f =~ ^tests/.*/([A-Za-z]+Tests)\.cs$ ]] && { out="$out|${BASH_REMATCH[1]}"; hit=1; }
    while IFS= read -r line; do
      read -ra globs <<< "${line%% -> *}"
      for g in "${globs[@]}"; do [[ $f == $g ]] && { out="$out|${line#* -> }"; hit=1; break; }; done
    done < $map
    [ $hit = 0 ] && [[ $f =~ ^(src/|content/|tests/|tools/Stabby\.(Cli|Lint)/|Directory\.Build|[^/]+\.slnx?$|global\.json|NuGet\.config|\.editorconfig) ]] && out="$out|$fb"
  done <<< "$changed"
  echo "$out"
}
explicit=0
if [ $full = 1 ]; then tf=""
elif [ -n "$1" ] && [[ "$1" != --* ]]; then tf="$1"; explicit=1
elif has '^(src/|tests/|content/|Directory\.Build\.[a-z]+|[^/]+\.sln[x]?|global\.json|NuGet\.config|\.editorconfig|tools/scripts/(check|env)\.sh$)'; then tf=""
else
  terms="Lint$(impact)"
  { [ $game = 1 ] || [ $unity = 1 ]; } && terms="$terms|ChunkZip|RuntimeParity|PoolSize"
  tf=$(tr '|' '\n' <<< "$terms" | grep -v '^$' | sort -u | sed 's/^/FullyQualifiedName~/' | paste -sd'|' -)
fi
alltests=0; [ -z "$tf" ] && alltests=1
parity=0
if [ $unity = 1 ] && { [ -z "$tf" ] || [[ "$tf" == *RuntimeParity* ]]; }; then parity=1; tf="${tf:+($tf)&}FullyQualifiedName!~RuntimeParity"; fi
[ $gen = 1 ] && [ $explicit = 0 ] && tf="${tf:+($tf)&}Category!=Sweep"
say "phases: tests${tf:+ ($tf)}$([ $gen = 1 ] && echo ", sweeps ($sg)")$([ $unity = 1 ] && echo ", unity")"
if ! dotnet build -c Release -v q > out/check/build.log 2>&1; then
  errs=$(grep -E "error [A-Z]+[0-9]*:" out/check/build.log | sed -E 's/ \[[^]]*\]$//; s#^[^(]*[\\/]##' | sort -u)
  [ -z "$errs" ] && errs=$(grep -v -E "^\s*$" out/check/build.log | tail -3)
  say "build: FAILED, $(grep -c . <<< "$errs") errors, $((SECONDS - t0)) s: $(head -1 <<< "$errs")"; sed -n 2,6p <<< "$errs"
  failed=build; row $((t0 - t_wait)) $((SECONDS - t0)) 1; exit 1
fi
say "build: ok, $((SECONDS - t0)) s"
if ! dotnet run --project tools/Stabby.Lint -c Release --no-build -- . > out/check/lint.log 2>&1; then
  errs=$(grep -v -E "^lint|lint problems$|^\s*$" out/check/lint.log)
  say "lint: FAILED, $(grep -c . <<< "$errs") problems: $(head -1 <<< "$errs")"; sed -n 2,6p <<< "$errs"
  failed=lint; row $((t0 - t_wait)) $((SECONDS - t0)) 1; exit 1
fi
say "lint: ok, $((SECONDS - t0)) s"
rm -f out/check/*.sum out/check/*.rc out/check/sweep256.log out/check/sweep512.log
phase_tests() {
  local s=$SECONDS rc=0 targs=(); [ -n "$tf" ] && targs=(--filter "$tf")
  STABBY_TEST_PREFETCH=$alltests dotnet test -c Release --no-build "${targs[@]}" --blame-hang-timeout 10m --blame-hang-dump-type none --logger "console;verbosity=normal" > out/check/test.log 2>&1 || rc=1
  { echo "tests: $(grep -h -E "No test matches|^Test Run (Successful|Failed|Aborted)" out/check/test.log | head -1) $(sed -n -E 's/^ *(Total tests|Passed|Failed): ([0-9]+)/\1 \2/p' out/check/test.log | paste -sd, - | sed 's/,/, /g'), $((SECONDS - s)) s"
    grep -E "^\s+Failed " out/check/test.log | head -5
    echo "slowest: $(awk '$1 == "Passed" && $NF == "s]" { t = 0; n = $2; sub(/\(.*/, "", n); sub(/.*\./, "", n); for (i = 3; i < NF; i++) { v = $i; gsub(/\[/, "", v); if ($(i+1) == "m") t += v * 60; else if ($(i+1) == "s]") t += v } print t, n }' out/check/test.log | sort -rn | head -3 | awk '{ printf "%s%s %d s", (NR > 1 ? ", " : ""), $2, $1 }')"; } > out/check/tests.sum
  grep -q "No test matches" out/check/test.log && rc=0
  echo $rc > out/check/tests.rc
}
phase_sweep() {
  local s=$SECONDS rc=0 line from=$((dseed - $1 + 1)); [ $from -lt 1 ] && from=1
  dotnet run --project tools/Stabby.Cli -c Release --no-build -- sweep --from $from --count $1 --size $2 --groups $sg --low-while out/check/busy > out/check/sweep$2.log 2>&1 || rc=1
  line=$(grep -E "seeds at" out/check/sweep$2.log | tail -1); [[ "$line" == *" 0 violations"* ]] || rc=1
  echo "sweep $2: $line, $((SECONDS - s)) s" > out/check/sweep$2.sum; echo $rc > out/check/sweep$2.rc
}
ps_main='if (Get-CimInstance Win32_Process -Filter "Name=''Unity.exe''" | Where-Object { $_.CommandLine -and $_.CommandLine.Replace("/", "\").ToLower().Contains($env:STABBY_ROOT.ToLower() + "\unity") }) { "open" }'
seed_library() {
  local src="${common%/.git}/unity/Library" s=$SECONDS
  [ -d unity/Library ] || [ ! -d "$src/Artifacts" ] && return 0
  [ -n "$(procs "$ps_main" "${common%/.git}")" ] && return 0
  robocopy "$(cygpath -w "$src")" "$(cygpath -w "$ROOT/unity/Library")" //E //MT:16 //R:0 //W:0 //NFL //NDL //NJH //NJS //NP \
    //XD BurstCache PlayerDataCache BuildPlayerData BuildWorkingDir TempArtifacts //XF "*-lock" ilpp.pid LastBuild.buildreport > /dev/null
  [ $? -lt 8 ] && echo ", Library seeded from main in $((SECONDS - s)) s" || { rm -rf unity/Library; echo ", Library seed failed"; }
}
phase_unity() {
  local s=$SECONDS done_at=0 stuck="" rc=0 up n seeded burst
  rm -f out/check/unity.log
  seeded=$(seed_library)
  "$UNITY_EXE" -batchmode -nographics -timestamps -executeMethod Stabby.Game.Editor.CompileCheck.Run -projectPath "$(cygpath -w "$ROOT/unity")" -logFile out/check/unity.log > /dev/null 2>&1 & up=$!
  while kill -0 $up 2> /dev/null; do
    [ $done_at = 0 ] && grep -q -E "Stabby check: exit|CodeReloadManager destroyed" out/check/unity.log 2> /dev/null && done_at=$SECONDS
    # Mono thread teardown sometimes hangs for minutes after the result is final
    if { [ $done_at != 0 ] && [ $((SECONDS - done_at)) -ge 5 ]; } || [ $((SECONDS - s)) -ge 1800 ]; then
      stuck=$([ $done_at = 0 ] && echo ", timed out" || echo ", stopped in a shutdown hang"); taskkill //F //PID "$(cat /proc/$up/winpid)" > /dev/null 2>&1; break
    fi
    sleep 0.5
  done
  wait $up 2> /dev/null
  [ "$stuck" = ", timed out" ] && rc=1
  n=$(grep -c -E "error CS|Burst error" out/check/unity.log); [ "$n" = 0 ] || rc=1
  burst=$(sed -n -E 's/.*Stabby check: exit, Burst (.*)/\1/p' out/check/unity.log | head -1 | tr -d '\r')
  [ $n = 0 ] && [[ "$burst" != Completed* ]] && { rc=1; stuck="$stuck, Burst ${burst:-did not run}"; }
  { echo "unity: $n CS/Burst errors, $((SECONDS - s)) s${burst:+ (Burst ${burst#Completed after })}$seeded$stuck"; grep -E "error CS|Burst error" out/check/unity.log | sort -u | head -5; } > out/check/unity.sum
  if [ $rc = 0 ] && [ $parity = 1 ]; then
    dotnet test -c Release --no-build --filter "FullyQualifiedName~RuntimeParity" > out/check/parity.log 2>&1 || rc=1
    echo "parity: $(grep -E "Passed!|Failed!" out/check/parity.log | sed -E 's/ - Stabby.*//' | tr -s ' ')" >> out/check/unity.sum
  fi
  echo $rc > out/check/unity.rc
}
touch out/check/busy
{ phase_tests & [ $unity = 1 ] && phase_unity & wait; rm -f out/check/busy; } & ph=$!
read -r n256 n512 <<< "${STABBY_SEEDS:-6 2}"
dseed=$(sed -n -E 's/.*const ulong DefaultSeed = ([0-9]+);.*/\1/p' tests/Stabby.World.Tests/TestWorlds.cs)
sp=""; [ $gen = 1 ] && { phase_sweep $n256 256 & sp=$!; phase_sweep $n512 512 & sp="$sp $!"; }
wait $ph $sp
fail=0
for p in tests sweep256 sweep512 unity; do
  [ -f out/check/$p.sum ] && cat out/check/$p.sum
  [ -f out/check/$p.rc ] && [ "$(cat out/check/$p.rc)" != 0 ] && { fail=1; failed="$failed $p"; }
done
[ -f out/check/tests.rc ] || { fail=1; [[ "$failed" == *tests* ]] || failed="$failed tests"; }
rm -f out/check/budget-first.out out/check/test-first.log out/check/sweep256-first.log out/check/sweep512-first.log
if ! bash tools/scripts/budget.sh out/check; then
  # A whole-machine stall freezes every phase at once; only a runaway that repeats alone, after one round warmed the caches, fails
  cp out/check/budget.out out/check/budget-first.out; mv out/check/test.log out/check/test-first.log 2> /dev/null
  [ "$STABBY_WORLD_CACHE" = read ] && export STABBY_WORLD_CACHE=1
  for round in 1 2; do
    say "runaway: round $round, rerunning $(grep -c '^RUNAWAY' out/check/budget.out) runaways alone"
    for z in $(sed -n -E 's/^RUNAWAY sweep ([0-9]+) .*/\1/p' out/check/budget.out | sort -u); do
      [ -f out/check/sweep$z-first.log ] || cp out/check/sweep$z.log out/check/sweep$z-first.log
      phase_sweep $([ $z = 256 ] && echo $n256 || echo $n512) $z; cat out/check/sweep$z.sum
      [ "$(cat out/check/sweep$z.rc)" != 0 ] && { fail=1; failed="$failed sweep$z"; }
    done
    rt=$(sed -n -E 's/^RUNAWAY test ([^:]+):.*/FullyQualifiedName~\1/p' out/check/budget.out | paste -sd'|' -)
    rm -f out/check/test.log
    if [ -n "$rt" ]; then
      dotnet test -c Release --no-build --filter "$rt" --blame-hang-timeout 10m --blame-hang-dump-type none --logger "console;verbosity=normal" > out/check/test.log 2>&1 \
        || { fail=1; failed="$failed rerun-tests"; grep -E "^\s+Failed " out/check/test.log | head -5; }
    fi
    bash tools/scripts/budget.sh out/check > /dev/null && { failed="$failed runaway-cleared"; break; }
    [ $round = 2 ] && { fail=1; failed="$failed runaway"; cat out/check/budget.out; }
  done
fi
bad=$(git diff --name-only "$base" | xargs -r git ls-files --eol 2> /dev/null | grep -v -E "w/(lf|-text|none)" | grep -v "binary")
[ -z "$bad" ] && say "eol: ok" || { say "eol: NOT LF"; echo "$bad"; fail=1; failed="$failed eol"; }
nc=$(git diff "$base" -- '*.cs' '*.shader' '*.hlsl' '*.compute' | grep -c -E "^\+\s*(//|/\*)")
say "new comment lines: $nc (reason lines only, rule 7)"
say "total: $((SECONDS - t0)) s"
[ $merge = 1 ] && [ $((SECONDS - t0)) -gt 720 ] && say "BUDGET merge check: $((SECONDS - t0)) s, budget 720 s"
if [ $fail = 0 ] && [ $alltests = 1 ] && [ $nounity = 0 ]; then
  dirty=$(git status --porcelain --untracked-files=no | cut -c4- | grep -v -E '^unity/(Assets/Scenes/|ProjectSettings/|Assets/[^/]+\.asset$)')
  if [ -z "$dirty" ]; then
    mkdir -p "$passes"; find "$passes" -type f -mtime +7 -delete 2> /dev/null
    echo "$(date '+%F %T') $(git branch --show-current) $(git rev-parse --short HEAD)" > "$passes/$(git rev-parse 'HEAD^{tree}')"
    say "cache: full pass recorded for tree $(git rev-parse --short 'HEAD^{tree}')"
  fi
fi
[ $fail = 0 ] && say "result: ok${failed:+ ($(echo $failed))}" || say "result: FAILED ($(echo $failed))"
row $((t0 - t_wait)) $((SECONDS - t0)) $fail
exit $fail
