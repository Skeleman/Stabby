#!/usr/bin/env bash
# Lane check: one call, summary lines only. Usage: check.sh [test-filter] [--no-unity] [--full|--merge] [--probe]
# Build, then tests, sweeps and the Unity compile at once; phases the diff cannot affect are skipped
# (--full forces all; --merge forces build and Unity, all tests and sweeps only when the diff can change generation). Sweeps run 6 seeds
# at 256 and 2 at 512 ending at TestWorlds.DefaultSeed for --merge and --full, and the default seed alone at each size for a lane
# check (STABBY_SEEDS="25 5" overrides; STABBY_ROTATE="10 2" swaps that many for date-rotated seeds from sweep-seeds.sh; daily.sh uses both).
# Tests follow tools/scripts/test-impact.txt for every diff: source files map to coverage areas (Trait Area on each test class, enforced by TestImpactTests) or test classes (core generation files, and src/, content/ or tools/Stabby.Cli files it does not map, run all; build and global files run all); Category=Daily tests run only with --full (daily.sh); Category=Sweep tests skip
# when sweeps run. Time budgets (budget.sh) list SLOW lines and never fail; only failed tests or sweeps, or a hang, fail. How many check and slot.sh jobs run
# at once follows free memory and cores (slot-lock.sh): a job starts when free RAM covers its command's recent peak (max of its last 5 rows in
# stabby-checks.csv, else of its kind's) plus what the running jobs may still grow plus a tenth of RAM, or STABBY_CHECK_MIN_FREE_GB (12) with no peak yet;
# from the third job on, the mean cores of those runs must also fit, unless it needs at most a tenth of them and ends before the longest running job.
# Waiting jobs start in the order they came: a later one goes first only if, by its record, it ends before the older one could start (a running job past its record is taken to need half its age again) or leaves it room then.
# Children see STABBY_SLOT and a .NET heap cap; the test assembly exits without it (or CI).
# A check, alone or not, compares free RAM with that full-speed need; below it, it runs REDUCED instead of waiting: heap cap = free - growth - headroom - 2 GB
# (STABBY_CHECK_REST_GB), at most STABBY_TEST_HEAP_GB (24), and Unity and sweeps start after the tests; it waits only while that cap is
# under STABBY_CHECK_HEAP_FLOOR_GB (8). Reduced rows carry kind <kind>-reduced (kept out of full-speed peaks), lock/need holds the chosen
# need for other jobs' growth, and csv column 16 is the heap cap. STABBY_CHECK_FREE_GB pretends a free amount (testing). A --merge check shares when memory allows, never beside an alone job, and goes first: lane jobs run at lower CPU priority, and
# while it waits only a job with a peak up to STABBY_CHECK_REST_GB that ends before the longest running one starts. Scripts from before extra slots see only the first two, so a third job starts only while a script that knows about it holds one of them.
# Each holder's recorder writes lock/beat every 2 to 15 s with its
# processes' CPU time; a holder whose job died, whose beat is 3 min old or whose CPU time has not moved for 10 min has its
# recorded processes (lock/pids, this tree's only) stopped and loses the slot. A hang guard stops this check's recorded processes and fails it as hang when no test, sweep or Unity log has grown for 15 min (STABBY_HANG_SEC), or as runaway when its memory is past 1.5 times its record (the highest peak of its last 10 good and last 5 runs) and past that record plus a tenth of RAM, or with no good run past the free memory it was let in on; it touches lock/progress whenever a log grows, and a holder with no CPU or lock/progress change for 15 min loses the slot. Waits name the holders; stabby-slot.log records each
# wait, take, free, cut and runaway.
# Stale seed pins (seed-pins.txt for another GeneratorVersion, or an unpinned Want) are refreshed by pins.sh before the tests, timed on its own pins: line.
# Exit 1 if anything fails. Logs in out/check/.
# Without --full, sweeps run only the check groups tools/scripts/sweep-impact.txt maps the diff to; a file marked skin there (material colours, sheen, loaders) runs no sweep when its diff touches no strata, hardness or ground-layer text.
# A scoped lane check skips Tier=T3 tests unless the diff maps to generator code (gen=1); --plan prints the tiers run and skipped.
# --plan prints the phases and exits; STABBY_PLAN_RANGE=<base>..<tip> plans a past diff, STABBY_PLAN_FILES="a b" a list of files.
[ -n "$STABBY_SLOT" ] && { echo "check.sh takes its own slot; run it outside slot.sh"; exit 2; }
. "$(dirname "$0")/env.sh"; cd "$ROOT"; mkdir -p out/check
args=" $* "; full=0; [[ "$args" == *" --full "* ]] && full=1
merge=0; [[ "$args" == *" --merge "* ]] && merge=1
[ $merge = 1 ] && export STABBY_WORLD_CACHE=${STABBY_WORLD_CACHE:-read}
nounity=0; [[ "$args" == *" --no-unity "* ]] && nounity=1
probe=0; [[ "$args" == *" --probe "* ]] && probe=1
plan=0; [[ "$args" == *" --plan "* ]] && plan=1
say() { echo "$*"; }
common="$(cd "$(git rev-parse --git-common-dir)" && pwd)"; passes="$common/stabby-check-pass"
t_wait=$SECONDS; failed=""
mode=scoped; [ $merge = 1 ] && mode=merge; [ $full = 1 ] && mode=full
kind=check-$mode; [ $merge = 1 ] && kind=merge; kind=${STABBY_JOB_KIND:-$kind}
row() { local r; r="$(date '+%F %T'),$(git branch --show-current),$mode,${gen:-0},$1,$2,$3,${failed# },$kind,$(peak_gb),$([ "$3" = 1 ] && bash tools/scripts/fail-classes.sh out/check "$failed" --csv),$(peak_gb cpeak),$(bash tools/scripts/build-summary.sh out/check/builds.log --csv),${heapused},$(cores_used)"; echo "$r" >> "$common/stabby-checks.csv"; bash tools/scripts/check-archive.sh out/check "$r" "${failed# }" "$3"; rowed=1; }
. "$(dirname "$0")/slot-lock.sh"; scale=1; heapused=""
[ $plan = 0 ] && { take_slot || { failed=lock; row $((SECONDS - t_wait)) 0 1; exit 1; }; rm -f out/check/cut out/check/hang; touch out/check/start; }
export STABBY_SLOT=1
export STABBY_TEST_WAITLOG="$PWD/out/check/wait.log"
heapused=$heap
export DOTNET_GCHeapHardLimit=$(printf 0x%x $(( heap << 30 ))) DOTNET_GCConserveMemory=${DOTNET_GCConserveMemory:-5}
[ $plan = 0 ] && trap '[ -z "$rowed" ] && { failed+=" killed"; row $((${t0:-$SECONDS} - t_wait)) $((SECONDS - ${t0:-$SECONDS})) 1; }; free_slot; rm -rf out/check/busy' EXIT; trap 'echo "$(date +%T) this check was stopped by a signal" >> out/check/cut; exit 130' INT TERM
t0=$SECONDS
base=$(git merge-base HEAD origin/main); tip=""
[ -n "$STABBY_PLAN_RANGE" ] && { base=${STABBY_PLAN_RANGE%%..*}; tip=${STABBY_PLAN_RANGE##*..}; }
changed=$({ git diff --name-only "$base" $tip; [ -z "$tip" ] && git ls-files --others --exclude-standard -- . ':(exclude).claude/worktrees' ':(exclude)Library'; } | sort -u)
[ -n "$STABBY_PLAN_FILES" ] && changed=$(tr ' ' '\n' <<< "$STABBY_PLAN_FILES")
has() { grep -q -E "$1" <<< "$changed"; }
gen=0; game=0; unity=0
if [ $full = 1 ] || has '^(Directory\.Build\.[a-z]+|[^/]+\.sln[x]?|global\.json|NuGet\.config|\.editorconfig|tools/scripts/(check|env)\.sh$)'; then gen=1; game=1; unity=1
elif [ $merge = 1 ]; then game=1; unity=1; has '^(src/|content/|tools/Stabby\.(Cli|Cache)/)' && gen=1
else
  has '^(src/|content/|tools/Stabby\.(Cli|Cache)/)' && gen=1
  has '^(unity/|tools/Stabby\.Lint/|lint-allow\.txt)' && game=1
  has '^(unity/(Packages|ProjectSettings)/|(unity|src/Stabby\.(World|Content))/.*\.(cs|asmdef|asmref|rsp|dll|shader|hlsl|cginc|compute)(\.meta)?$|src/Stabby\.(World|Content)/package\.json$)' && unity=1
fi
[ $nounity = 1 ] && unity=0
skin_file() {
  local pat sel
  while read -r pat sel; do [ "$sel" = skin ] && [[ "$1" == $pat ]] && break; pat=""; done < tools/scripts/sweep-impact.txt
  [ -n "$pat" ] && [ -z "$(git ls-files --others --exclude-standard -- "$1")" ] && ! git diff -U0 "$base" $tip -- "$1" | grep -E '^[+-][^+-]' | grep -qiE 'hardness|thick|strat|layer|altitude|slope|abovewater|forest'
}
sweep_groups() {
  local f pat sel hit groups=core live=0
  while read -r f; do
    [[ "$f" =~ ^(src/|content/|tools/Stabby\.(Cli|Cache)/) ]] || continue
    hit=0
    skin_file "$f" && continue
    while read -r pat sel; do
      [ -n "$pat" ] && [[ "$f" == $pat ]] || continue
      [ "$sel" = skin ] && continue
      hit=1; [ "$sel" = all ] && { echo all; return; }
      groups="$groups,$sel"
    done < tools/scripts/sweep-impact.txt
    [ $hit = 0 ] && { echo all; return; }
    live=1
  done <<< "$changed"
  [ $live = 0 ] && { echo none; return; }
  tr ',' '\n' <<< "$groups" | sort -u | paste -sd, -
}
sg=all
[ $full = 0 ] && ! has '^(Directory\.Build\.[a-z]+|[^/]+\.sln[x]?|global\.json|NuGet\.config|\.editorconfig|tools/scripts/(check|env)\.sh$)' && sg=$(sweep_groups)
[ "$sg" = none ] && gen=0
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
    [ $hit = 0 ] && [[ $f =~ ^(src/|content/|tests/|tools/Stabby\.(Cli|Cache)/) ]] && out="$out|ALL"
    [ $hit = 0 ] && [[ $f =~ ^(tools/Stabby\.Lint/|Directory\.Build|[^/]+\.slnx?$|global\.json|NuGet\.config|\.editorconfig) ]] && out="$out|$fb"
  done <<< "$changed"
  echo "$out"
}
explicit=0
if [ $full = 1 ]; then tf=""
elif [ -n "$1" ] && [[ "$1" != --* ]]; then tf="$1"; explicit=1
elif has '^(Directory\.Build\.[a-z]+|[^/]+\.sln[x]?|global\.json|NuGet\.config|\.editorconfig|tools/scripts/(check|env)\.sh$)'; then tf=""
else
  terms="Lint$(impact)"
  { [ $game = 1 ] || [ $unity = 1 ]; } && terms="$terms|ChunkZip|RuntimeParity|PoolSize"
  [[ "$terms" == *"|ALL"* ]] || tf=$(tr '|' '\n' <<< "$terms" | grep -v '^$' | sort -u | sed -E 's/^(Terrain|Water|Caves|Rock|Towns|Roads|Discoveries|Objects|Creatures|Sky|Mesh|Content|Materials|Tools)$/Area=\1/; t; s/^/FullyQualifiedName~/' | paste -sd'|' -)
fi
alltests=0; [ -z "$tf" ] && alltests=1
parity=0
if [ $unity = 1 ] && { [ -z "$tf" ] || [[ "$tf" == *RuntimeParity* ]]; }; then parity=1; tf="${tf:+($tf)&}FullyQualifiedName!~RuntimeParity"; fi
[ $gen = 1 ] && [ $explicit = 0 ] && tf="${tf:+($tf)&}Category!=Sweep"
[ $full = 0 ] && [ $explicit = 0 ] && tf="${tf:+($tf)&}Category!=Daily"
tiers="run T0-T4"; [ $mode = scoped ] && [ $gen = 0 ] && [ $explicit = 0 ] && { tf="${tf:+($tf)&}Tier!=T3"; tiers="run T0-T2 and T4, skip T3 (diff maps to no generator code)"; }
[ $plan = 0 ] && if [ "$reduced" = 1 ]; then
  say "memory: REDUCED, $freegb GB free < full-speed need $fullneed GB; heap cap $heap GB (full $heap_full), Unity and sweeps after the tests; earlier reduced runs: $(awk -F, '$9 ~ /^(check|merge|daily)/ { n++; if ($9 ~ /-reduced$/) r++ } END { printf "%d of the last %d checks", r, n }' <(tail -n 200 "$common/stabby-checks.csv"))"
else say "memory: full speed, heap cap $heap GB, $freegb GB free"; fi
say "tiers: $tiers"
say "phases: tests${tf:+ ($tf)}$([ $gen = 1 ] && echo ", sweeps ($sg)")$([ $unity = 1 ] && echo ", unity")"
[ $plan = 1 ] && exit 0
tb=$SECONDS
if ! dotnet build -c Release -v q > out/check/build.log 2>&1; then
  errs=$(grep -E "error [A-Z]+[0-9]*:" out/check/build.log | sed -E 's/ \[[^]]*\]$//; s#^[^(]*[\\/]##' | sort -u)
  [ -z "$errs" ] && errs=$(grep -v -E "^\s*$" out/check/build.log | tail -3)
  say "build: FAILED, $(grep -c . <<< "$errs") errors, $((SECONDS - t0)) s: $(head -1 <<< "$errs")"; sed -n 2,6p <<< "$errs"
  failed=build; row $((t0 - t_wait)) $((SECONDS - t0)) 1; exit 1
fi
say "build: ok, $((SECONDS - tb)) s"
rm -f out/check/*.sum out/check/*.rc out/check/pins.progress out/check/sweep256.log out/check/sweep512.log
{ dotnet run --project tools/Stabby.Lint -c Release --no-build -- . > out/check/lint.log 2>&1; echo $? > out/check/lint.rc; } & lp=$!
skips() { awk '/\[SKIP\]/ { n = $(NF - 1); sub(/.*\./, "", n); getline; sub(/\r$/, ""); sub(/^.*\] +/, ""); sub(/^ +/, ""); print "SKIPPED " n ": " $0 }' "$1"; }
phase_tests() {
  local s=$SECONDS rc=0 targs=(); [ -n "$tf" ] && targs=(--filter "$tf")
  rm -f out/check/mem.log out/check/tests.trx out/check/wait.log out/check/pins.log out/check/worlds.log out/check/builds.log out/check/needs.txt
  STABBY_LINTED=1 STABBY_TEST_MEMLOG="$PWD/out/check/mem.log" STABBY_TEST_NEEDS="$PWD/out/check/needs.txt" STABBY_TEST_PREFETCH=${STABBY_TEST_PREFETCH:-0} dotnet test -c Release --no-build "${targs[@]}" --logger "console;verbosity=normal" --logger "trx;LogFileName=tests.trx" --results-directory out/check > out/check/test.log 2>&1 || rc=1
  { echo "tests: $(grep -h -E "No test matches|^Test Run (Successful|Failed|Aborted)" out/check/test.log | head -1) $(sed -n -E 's/^ *(Total tests|Passed|Failed|Skipped): ([0-9]+)/\1 \2/p' out/check/test.log | paste -sd, - | sed 's/,/, /g'), $((SECONDS - s)) s"
    [ -f out/check/builds.log ] && bash tools/scripts/build-summary.sh out/check/builds.log
    grep -E "^\s+Failed " out/check/test.log | head -5
    skips out/check/test.log | grep -v "scans seeds"
    [ $full = 1 ] && [ -f out/check/needs.txt ] && ! cmp -s out/check/needs.txt tests/Stabby.World.Tests/needs.txt && echo "needs: manifest stale, $(diff out/check/needs.txt tests/Stabby.World.Tests/needs.txt | grep -c '^<') tests differ; cp out/check/needs.txt tests/Stabby.World.Tests/needs.txt"
    [ -f out/check/pins.log ] && cat out/check/pins.log
    [ -f out/check/worlds.log ] && for w in worlds "small worlds"; do awk -v w="$w" '($2 ~ /-/) == (w != "worlds") { k = $2 "@" $3; s[k] = 1; if ($1 !~ /^load/) t[k] += $4 } END { for (k in s) print t[k] + 0, k }' out/check/worlds.log | sort -rn | awk -v w="$w" '{ n++; a += $1; if (NR <= 5) top = top sprintf("%s%s %d s", NR > 1 ? ", " : "", $2, $1) } END { if (n) printf "%s: %d distinct seed@size, %d s generating and placing; largest %s\n", w, n, a, top }'; done
    [ -f out/check/mem.log ] && echo "test memory: $(cat out/check/mem.log); job peak so far $(peak_gb) GB"
    [ -f out/check/wait.log ] && awk '$1 == "WAIT" { n++; t += $3 } END { printf "waits on the world gate or shared builds (not counted in budgets): %d tests, %d s\n", n, t }' out/check/wait.log
    echo "slowest: $(awk '$1 == "Passed" && $NF == "s]" { t = 0; n = $2; sub(/\(.*/, "", n); sub(/.*\./, "", n); for (i = 3; i < NF; i++) { v = $i; gsub(/\[/, "", v); if ($(i+1) == "m") t += v * 60; else if ($(i+1) == "s]") t += v } print t, n }' out/check/test.log | sort -rn | head -3 | awk '{ printf "%s%s %d s", (NR > 1 ? ", " : ""), $2, $1 }')"; } > out/check/tests.sum
  grep -q "No test matches" out/check/test.log && rc=0
  echo $rc > out/check/tests.rc
}
phase_sweep() {
  local s=$SECONDS rc=0 line seeds rot
  [ $2 = 512 ] && while [ ! -f out/check/pins.rc ] && kill -0 $ph 2> /dev/null; do sleep 2; done
  seeds=$(bash tools/scripts/sweep-seeds.sh $1 ${3:-0} $dseed)
  dotnet run --project tools/Stabby.Cli -c Release --no-build -- sweep --seeds $seeds --size $2 --groups $sg --low-while out/check/busy --work-baseline tools/scripts/work-baseline.txt $([ "${STABBY_JOB_KIND:-}" = daily ] && echo --record 1) > out/check/sweep$2.log 2>&1 || rc=1
  line=$(grep -E "seeds at" out/check/sweep$2.log | tail -1); [[ "$line" == *" 0 violations"* ]] || rc=1
  rot=$(tr , '\n' <<< "$seeds" | tail -n "${3:-0}" | paste -sd, -)
  echo "sweep $2: $line, $((SECONDS - s)) s${rot:+, rotating seeds $rot}" > out/check/sweep$2.sum; echo $rc > out/check/sweep$2.rc
  grep -h -E "^  seed [0-9]+ size [0-9]+:" out/check/sweep$2.log | head -5 >> out/check/sweep$2.sum
  grep -h -E "^  (known on main|main's list|nothing recorded)" out/check/sweep$2.log | head -$([ "${STABBY_JOB_KIND:-}" = daily ] && echo 1000 || echo 5) >> out/check/sweep$2.sum
  grep -h "WARN work" out/check/sweep$2.log | head -8 >> out/check/sweep$2.sum
}
phase_pins() { bash tools/scripts/pins.sh --if-stale --no-build > out/check/pins.sum; echo $? > out/check/pins.rc; }
ps_main='if (Get-CimInstance Win32_Process -Filter "Name=''Unity.exe''" | Where-Object { $_.CommandLine -and $_.CommandLine.Replace("/", "\").ToLower().Contains($env:STABBY_ROOT.ToLower() + "\unity") }) { "open" }'
seed_library() {
  local src="${common%/.git}/unity/Library" s=$SECONDS
  [ -d unity/Library ] || [ ! -d "$src/Artifacts" ] && return 0
  [ -n "$(procs "$ps_main" "${common%/.git}")" ] && return 0
  robocopy "$(cygpath -w "$src")" "$(cygpath -w "$ROOT/unity/Library")" //E //MT:16 //R:0 //W:0 //NFL //NDL //NJH //NJS //NP \
    //XD BurstCache PlayerDataCache BuildPlayerData BuildWorkingDir TempArtifacts //XF "*-lock" ilpp.pid LastBuild.buildreport "*.dag" "*.dag.*" "*.dag_*" "*.UnityAdditionalFile.txt" > /dev/null
  [ $? -lt 8 ] || { rm -rf unity/Library; echo ", Library seed failed"; return 0; }
  seed_burst "$src/BurstCache/JIT" unity/Library/BurstCache/JIT
  echo ", Library seeded from main in $((SECONDS - s)) s"
}
seed_burst() {
  [ -d "$1" ] || return 0
  # Package entries are content-keyed and save ~65 s; hash-named dll/pdb never change, so links cost no disk
  robocopy "$(cygpath -w "$1")" "$(cygpath -w "$ROOT/$2")" //E //MT:16 //R:0 //W:0 //NFL //NDL //NJH //NJS //NP //XF "*.dll" "*.pdb" > /dev/null
  [ $? -lt 8 ] && find "$1" -maxdepth 1 \( -name "*.dll" -o -name "*.pdb" \) -exec cp -l -t "$2" {} + 2> /dev/null || rm -rf unity/Library/BurstCache
}
phase_unity() {
  local s=$SECONDS done_at=0 stuck="" rc=0 up n seeded burst skipped
  seeded=$(seed_library)
  "$UNITY_EXE" -batchmode -nographics -timestamps -executeMethod Stabby.Game.Editor.CompileCheck.Run -projectPath "$(cygpath -w "$ROOT/unity")" -logFile "$ulog" > /dev/null 2>&1 & up=$!
  while kill -0 $up 2> /dev/null; do
    [ $done_at = 0 ] && grep -q -E "Stabby check: exit|CodeReloadManager destroyed" "$ulog" 2> /dev/null && done_at=$SECONDS
    # Mono thread teardown sometimes hangs for minutes after the result is final
    if [ $done_at != 0 ] && [ $((SECONDS - done_at)) -ge 5 ]; then
      stuck=", stopped in a shutdown hang"; taskkill //F //PID "$(cat /proc/$up/winpid)" > /dev/null 2>&1; break
    fi
    sleep 0.5
  done
  wait $up 2> /dev/null
  n=$(grep -c -E "error CS|Burst error|Stabby (shader|terrain|column) error" "$ulog"); [ "$n" = 0 ] || rc=1
  burst=$(sed -n -E 's/.*Stabby check: exit, Burst (.*)/\1/p' "$ulog" | head -1 | tr -d '\r')
  [ $n = 0 ] && [[ "$burst" != Completed* ]] && { rc=1; stuck="$stuck, Burst ${burst:-did not run}"; }
  { echo "unity: $n CS/Burst/shader/terrain/column errors, $((SECONDS - s)) s${burst:+ (Burst ${burst#Completed after })}$seeded$stuck"; grep -E "error CS|Burst error|Stabby (shader|terrain|column) error" "$ulog" | sort -u | head -5; } > out/check/unity.sum
  if [ $rc = 0 ] && [ $parity = 1 ]; then
    while [ ! -f out/check/tests.rc ]; do sleep 2; done
    dotnet test -c Release --no-build --filter "FullyQualifiedName~RuntimeParity" --logger "console;verbosity=normal" > out/check/parity.log 2>&1 || rc=1
    n=$(grep -c -E "^\s+Passed Stabby" out/check/parity.log); skipped=$(skips out/check/parity.log)
    [ "$n" != 0 ] && [ -z "$skipped" ] || rc=1
    echo "parity: $n compared and equal, $(grep -c -E "^\s+Failed Stabby" out/check/parity.log) differ${skipped:+; $skipped}$(grep -o -m1 -E " \[[0-9][^]]* m?s\]" out/check/parity.log)" >> out/check/unity.sum
  fi
  echo $rc > out/check/unity.rc
}
rm -f out/check/hang; rm -f out/check/unity*.log 2> /dev/null; ulog=out/check/unity-$$.log
hang_guard out/check/hang out/check/pins.progress out/check/test.log out/check/sweep256.log out/check/sweep512.log "$ulog" out/check/parity.log &
hg=$!
touch out/check/busy
if [ "$reduced" = 1 ]; then
  phase_pins; phase_tests; rm -f out/check/busy; ph=""; [ $unity = 1 ] && [ ! -f out/check/hang ] && { phase_unity & ph=$!; }
else { { phase_pins; phase_tests; } & [ $unity = 1 ] && phase_unity & wait; rm -f out/check/busy; } & ph=$!; fi
dflt="6 2"; [ $mode = scoped ] && dflt="1 1"
read -r n256 n512 <<< "${STABBY_SEEDS:-$dflt}"
read -r r256 r512 <<< "${STABBY_ROTATE:-0 0}"
dseed=$(sed -n -E 's/.*const ulong DefaultSeed = ([0-9]+);.*/\1/p' tests/Stabby.World.Tests/TestWorlds.cs)
sp=""; [ $gen = 1 ] && [ ! -f out/check/hang ] && { phase_sweep $n256 256 $r256 & sp=$!; phase_sweep $n512 512 $r512 & sp="$sp $!"; }
[ -n "$ph$sp" ] && wait $ph $sp
wait $lp; kill $hg 2> /dev/null
if [ "$(cat out/check/lint.rc 2> /dev/null)" != 0 ]; then
  errs=$(grep -v -E "^lint|lint problems$|^\s*$" out/check/lint.log)
  say "lint: FAILED, $(grep -c . <<< "$errs") problems: $(head -1 <<< "$errs")"; sed -n 2,6p <<< "$errs"; lintfail=1
else say "lint: ok"; fi
fail=0
[ -f out/check/hang ] && { fail=1; read -r stop < out/check/hang; failed="$failed ${stop%%,*}"; say "$stop, stopped this check's processes"; }
[ "$lintfail" = 1 ] && { fail=1; failed="$failed lint"; }
if [ $probe = 1 ]; then
  s=$SECONDS; rm -f out/check/probe.log
  STABBY_BUILD_PROBE=1 STABBY_TEST_BUILDLOG="$PWD/out/check/probe.log" dotnet test -c Release --no-build --filter "FullyQualifiedName~BuildMemoryTests.Probe" > out/check/probe-test.log 2>&1 && [ -s out/check/probe.log ] || { fail=1; failed="$failed probe"; }
  say "probe: $((SECONDS - s)) s, build memory: $(sort -t' ' -k2 -rn out/check/probe.log 2> /dev/null | head -5 | awk '{ printf "%s%s %s GB %s s", (NR > 1 ? ", " : ""), $1, $2, $4 }')"
  grep GREW out/check/probe.log 2> /dev/null | sed 's/^/build memory grew: /'
fi
for p in pins tests sweep256 sweep512 unity; do
  [ -f out/check/$p.sum ] && cat out/check/$p.sum
  [ -f out/check/$p.rc ] && [ "$(cat out/check/$p.rc)" != 0 ] && { fail=1; failed="$failed $p"; }
done
[ -f out/check/tests.rc ] || { fail=1; [[ "$failed" == *tests* ]] || failed="$failed tests"; }
bash tools/scripts/budget.sh out/check
bad=$(git diff --name-only "$base" | xargs -r git ls-files --eol 2> /dev/null | grep -v -E "w/(lf|-text|none)" | grep -v "binary")
[ -z "$bad" ] && say "eol: ok" || { say "eol: NOT LF"; echo "$bad"; fail=1; failed="$failed eol"; }
nc=$(git diff "$base" -- '*.cs' '*.shader' '*.hlsl' '*.compute' | grep -c -E "^\+\s*(//|/\*)")
say "new comment lines: $nc (reason lines only, rule 7)"
say "total: $((SECONDS - t0)) s"
[ $merge = 1 ] && [ $((SECONDS - t0)) -gt 720 ] && say "SLOW merge check: $((SECONDS - t0)) s, budget 720 s"
if [ $fail = 0 ] && [ $alltests = 1 ] && [ $nounity = 0 ] && { [ $gen = 0 ] || [ "$mode" != scoped ]; }; then
  dirty=$(git status --porcelain --untracked-files=no | cut -c4- | grep -v -E '^unity/(Assets/Scenes/|ProjectSettings/|Assets/[^/]+\.asset$)')
  if [ -z "$dirty" ]; then
    mkdir -p "$passes"; find "$passes" -type f -mtime +7 -delete 2> /dev/null
    echo "$(date '+%F %T') $(git branch --show-current) $(git rev-parse --short HEAD)" > "$passes/$(git rev-parse 'HEAD^{tree}')"
    say "cache: full pass recorded for tree $(git rev-parse --short 'HEAD^{tree}')"
  fi
fi
[ $fail = 0 ] && say "result: ok${failed:+ ($(echo $failed))}" || { say "result: FAILED ($(echo $failed))"; bash tools/scripts/fail-classes.sh out/check "$failed"; }
row $((t0 - t_wait)) $((SECONDS - t0)) $fail
exit $fail
