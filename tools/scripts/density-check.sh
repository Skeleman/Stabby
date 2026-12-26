#!/usr/bin/env bash
# Density budgets: density-check.sh [--seed S] [--repeat N] [--compare-only file.csv]. Bakes seed S (default 3)
# at the game's size for 1x and 2x if missing, runs the density capture for both into out/perf/density-check (N rounds
# alternating 1x and 2x, keeping the lowest _ms and _s value per view so GPU waits settle), then compares
# the rows with tools/perf/density-budgets.txt. count lines are 1x ceilings (view * means every view),
# ratio lines cap the mean per-view 2x/1x growth, time lines only warn. Exit 1 on a count or ratio breach,
# 2 when the bench cannot run (under 10 GB free, more than 2 other batch editors, failed bake or capture).
# --poses [name,name] times nothing: at 1x it checks every stored pose, picks the named ones and those inside rock or
# under water again by their rule, writes them to tools/perf and leaves a picture of each view in out/unity/game.
set -u
source_env() { set +u; source tools/scripts/env.sh; set -u; }
cd "$(dirname "$0")/../.."
source_env "$@"
seed=3; csv=""; repeat=1; poses=0; again=""; size=$(sed -n -E 's/.*const int GameSize = ([0-9]+);.*/\1/p' src/Stabby.World/WorldConfig.cs)
while [ $# -gt 0 ]; do
  case "$1" in
    --seed) seed="$2"; shift 2 ;;
    --poses) poses=1; shift; case "${1:---}" in --*) ;; *) again="$1"; shift ;; esac ;;
    --compare-only) csv="$2"; shift 2 ;;
    --repeat) repeat="$2"; shift 2 ;;
    *) echo "unknown argument $1"; exit 2 ;;
  esac
done
budgets=tools/perf/density-budgets.txt

if [ -z "$csv" ]; then
  free=$(powershell -NoProfile -Command "[int]((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1024)" 2>/dev/null | tr -d '\r')
  editors=$(powershell -NoProfile -Command "@(Get-CimInstance Win32_Process -Filter \"Name='Unity.exe'\" | ? { \$_.CommandLine -match '-batchmode' -and \$_.CommandLine -notmatch 'AssetImportWorker' }).Count" 2>/dev/null | tr -d '\r')
  [ "${free:-0}" -ge 10240 ] || { echo "density-check: ${free:-?} MB free, needs 10240"; exit 2; }
  [ "${editors:-0}" -le 2 ] || { echo "density-check: $editors batch editors running, at most 2 allowed"; exit 2; }
  dir=out/perf/density-check
  mkdir -p "$dir" out/maps out/unity
  rm -f "$dir/density.csv"
  [ -f "tools/perf/density-poses-seed$seed.txt" ] && cp "tools/perf/density-poses-seed$seed.txt" "$dir/"
  known="$(git rev-parse --git-common-dir)/stabby-known/run.log"
  step() {
    local label=$1 log=$2 t0=$SECONDS told=$SECONDS size=0 now pid rc; shift 2
    echo "density-check: $label started"
    "$@" > "$log" 2>&1 & pid=$!
    while kill -0 $pid 2> /dev/null; do
      sleep 5; now=$(( $(stat -c %s "$log" 2> /dev/null || echo 0) + $(stat -c %s "$known" 2> /dev/null || echo 0) ))
      if [ $now != $size ] && [ $((SECONDS - told)) -ge 30 ]; then size=$now; told=$SECONDS; echo "density-check: $label $((SECONDS - t0)) s, logs at $((now / 1024)) KB"; fi
    done
    wait $pid; rc=$?
    echo "density-check: $label ended after $((SECONDS - t0)) s (exit $rc)"
    return $rc
  }
  for d in $([ $poses = 1 ] && echo 1 || echo 1 2); do
    map="out/maps/seed$seed-$size$([ "$d" = 1 ] || echo "-d$d").stabbymap"
    if [ -f "$map" ]; then echo "density-check: bake x$d skipped, $map exists"; else
      step "bake x$d" "out/unity/density-bake-$d.log" dotnet run -c Release --project tools/Stabby.Cli -- bake --seed "$seed" --size "$size" --density "$d" \
        || { echo "density-check: bake seed $seed x$d failed, see out/unity/density-bake-$d.log"; exit 2; }
    fi
  done
  if [ $poses = 1 ]; then
    file="density-poses-seed$seed.txt"
    [ -f "tools/perf/$file" ] || { echo "density-check: no tools/perf/$file"; exit 2; }
    step "pose check" "out/unity/density-poses.log" env STABBY_LISTEN=local STABBY_CAPTURE_ONLY=density STABBY_SEED="$seed" STABBY_POSE_CHECK="${again:-none}" \
      STABBY_DENSITY_DIR="$(cygpath -w "$PWD/$dir")" timeout 1800 "$UNITY_EXE" -batchmode -projectPath unity -executeMethod Stabby.Game.Editor.GameCapture.Run -logFile - \
      || { echo "density-check: pose check seed $seed failed, see out/unity/density-poses.log"; exit 2; }
    grep -ho "density pose.*" out/unity/game/stats.txt | tr -d '\r' | tee "$dir/picked.txt"
    awk 'NR == FNR { if ($4 == "rule") { name = $3; sub(/^density pose /, ""); picked[name] = $0 } next } { print ($1 in picked) ? picked[$1] : $0 }' \
      "$dir/picked.txt" "tools/perf/$file" > "$dir/merged.txt" && cp "$dir/merged.txt" "tools/perf/$file"
    exit 0
  fi
  for round in $(seq 1 "$repeat"); do for d in 1 2; do
    step "capture x$d round $round of $repeat" "out/unity/density-$d.log" env STABBY_LISTEN=local STABBY_CAPTURE_ONLY=density STABBY_SEED="$seed" STABBY_OBJECT_DENSITY="$d" \
      STABBY_DENSITY_DIR="$(cygpath -w "$PWD/$dir")" timeout 1800 "$UNITY_EXE" -batchmode -projectPath unity -executeMethod Stabby.Game.Editor.GameCapture.Run -logFile - \
      || { echo "density-check: capture seed $seed x$d failed, see out/unity/density-$d.log"; exit 2; }
  done; done
  csv="$dir/density.csv"
fi
[ -f "$csv" ] || { echo "density-check: no $csv"; exit 2; }

awk -F, -v seed="$seed" -v budgets="$budgets" '
  BEGIN {
    while ((getline l < budgets) > 0) {
      n = split(l, f, " ")
      if (f[1] == "count" && f[2] == seed) { cnt[++nc] = f[3] SUBSEP f[4]; cmax[nc] = f[5] }
      else if (f[1] == "ratio") { rat[++nr] = f[2]; rmax[nr] = f[3] }
      else if (f[1] == "time") { tim[++nt] = f[2] SUBSEP f[3]; tmax[nt] = f[4] }
    }
    printf "%-6s %-11s %-24s %12s %12s  %s\n", "kind", "view", "metric", "value", "limit", "result"
  }
  NR == 1 { for (i = 1; i <= NF; i++) col[$i] = i; next }
  $1 == seed { for (m in col) if ($col[m] != "" && (!(($2, $3, m) in v) || m !~ /_(ms|s)$/ || $col[m] + 0 < v[$2, $3, m] + 0)) v[$2, $3, m] = $col[m]; if ($2 == 1 && !($3 in seen)) { seen[$3] = 1; views[++nv] = $3 } }
  function row(kind, view, metric, value, limit, bad, fail) {
    r = value == "" ? "n/a" : !bad ? "ok" : fail ? "FAIL" : "WARN"
    if (r == "FAIL") failed++
    if (r == "WARN") warned++
    printf "%-6s %-11s %-24s %12s %12s  %s\n", kind, view, metric, value == "" ? "-" : value, limit, r
  }
  END {
    if (nv == 0) { print "density-check: no 1x rows for seed " seed; exit 2 }
    for (i = 1; i <= nc; i++) {
      split(cnt[i], k, SUBSEP)
      for (j = 1; j <= nv; j++) {
        if (k[1] != "*" && k[1] != views[j]) continue
        x = v[1, views[j], k[2]]; once = k[1] == "*" && k[2] ~ /^(placed_objects|object_chunks)$/
        row("count", once ? "all" : views[j], k[2], x, cmax[i], x != "" && x + 0 > cmax[i] + 0, 1)
        if (once) break
      }
    }
    for (i = 1; i <= nr; i++) {
      s = 0; c = 0
      for (j = 1; j <= nv; j++) { a = v[1, views[j], rat[i]]; b = v[2, views[j], rat[i]]; if (a != "" && b != "" && a + 0 > 0) { s += b / a; c++ } }
      x = c ? sprintf("%.3f", s / c) : ""
      row("ratio", "mean", rat[i], x, rmax[i], x != "" && x + 0 > rmax[i] + 0, 1)
    }
    for (i = 1; i <= nt; i++) {
      split(tim[i], k, SUBSEP); x = ""
      for (j = 1; j <= nv; j++) { y = v[k[1], views[j], k[2]]; if (y != "" && (x == "" || y + 0 > x + 0)) x = y }
      row("time", "max x" k[1], k[2], x, tmax[i], x != "" && x + 0 > tmax[i] + 0, 0)
    }
    printf "density-check seed %s: %d views, %d count/ratio breaches, %d timing warnings\n", seed, nv, failed, warned
    exit failed ? 1 : 0
  }' "$csv"
