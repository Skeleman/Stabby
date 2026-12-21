#!/usr/bin/env bash
# Seed pins: rescans TestSeeds Wants whose pins are stale, in a check slot, and writes seed-pins.txt.
# Usage: pins.sh [--if-stale] [--no-build] [--all] [Want...]
#   --if-stale  run only when seed-pins.txt names another GeneratorVersion or lacks a Want at its size or the default world output pin (check.sh uses it)
#   --all       forget every pin and rescan from seed 1
#   Want...     also rebuild these pinned Wants and rescan the ones that lost their feature
# Pins that still hold are kept; a scan rebuilds the old pinned seeds first and searches further only for broken Wants.
# Prints one "pins:" line with the time, then the scan lines from pins.log, including FRAGILE warnings for a pin in the
# last quarter of TestSeeds.Last or the only hit of a fully scanned range. Tests never scan; they fail on a stale pin.
# Each pin that moved or stayed unfound gets a MOVE line: Want, size, old -> new seed, generators and a reason (generator
# change, feature lost, Want or inputs changed under the same generator, new Want, size changed).
. "$(dirname "$0")/env.sh"; cd "$ROOT"
ifstale=0; build=1; all=0; names=()
for a in "$@"; do case $a in --if-stale) ifstale=1 ;; --no-build) build=0 ;; --all) all=1 ;; *) names+=("$a") ;; esac; done
pf=tests/Stabby.World.Tests/seed-pins.txt
gv=$(sed -n -E 's/.*const int GeneratorVersion = ([0-9]+);.*/\1/p' src/Stabby.World/WorldConfig.cs)
stale() {
  local was n s miss=""
  was=$(head -1 "$pf" 2> /dev/null)
  [ "$was" = "generator $gv" ] || { echo "${was:-no pins} -> generator $gv"; return; }
  while read -r n s; do grep -q "^$n $s " "$pf" || miss="$miss $n"; done < <(sed -n -E 's/.*static readonly Want ([A-Za-z0-9]+) = new\("[^"]*", ([0-9]+).*/\1 \2/p' tests/Stabby.World.Tests/TestSeeds.cs)
  grep -q "^output $gv " "$pf" || miss="$miss output"
  [ -n "$miss" ] && echo "unpinned:$miss"
}
why=$(stale)
[ $all = 1 ] && why="all pins forgotten"
[ ${#names[@]} -gt 0 ] && why="${why:+$why; }checking ${names[*]}"
[ $ifstale = 1 ] && [ -z "$why" ] && exit 0
[ -z "$why" ] && { echo "pins: current for generator $gv"; exit 0; }
log=${STABBY_TEST_WAITLOG:-$ROOT/out/pins/wait.log}; dir=$(dirname "$log"); mkdir -p "$dir"
rm -f "$dir/pins.log" "$dir/pins.progress" "$dir/pins-run.log"
s=$SECONDS
if [ $build = 1 ] && ! dotnet build -c Release -v q > "$dir/pins-run.log" 2>&1; then echo "pins: FAILED, build failed ($dir/pins-run.log)"; exit 1; fi
flag=STABBY_PINS; filter=Category=Pins; [ $all = 1 ] && { flag=STABBY_SCAN; filter=Category=Scan; }
env $flag=1 STABBY_PINS_CHECK="${names[*]}" STABBY_TEST_WAITLOG="$log" STABBY_JOB_KIND=${STABBY_JOB_KIND:-pins} bash tools/scripts/slot.sh bash -c 'tail -n0 -F "$1" 2> /dev/null & t=$!; shift; "$@"; r=$?; kill $t; exit $r' _ "$dir/pins.progress" dotnet test -c Release --no-build --filter "$filter" >> "$dir/pins-run.log" 2>&1; rc=$?
worlds=$(sed -n -E 's/.*scan at [0-9]+ for [^:]*: ([0-9]+) worlds.*/\1/p' "$dir/pins.log" 2> /dev/null | awk '{ n += $1 } END { print n + 0 }')
fr=$(grep -c "^FRAGILE" "$dir/pins.log" 2> /dev/null); [ "$fr" = 0 ] && fr=
mv=$(grep -c "^MOVE" "$dir/pins.log" 2> /dev/null); [ "$mv" = 0 ] && mv=
if [ $rc = 0 ]; then echo "pins: $why, ${worlds:-0} worlds scanned, $((SECONDS - s)) s${mv:+, $mv MOVE (evidence to review, not an acceptance)}${fr:+, $fr FRAGILE (warning: pin late in or alone in its scan range)}"
else echo "pins: FAILED, $why, $((SECONDS - s)) s: $(grep -E "^\s+Failed |error" "$dir/pins-run.log" | head -1 | tr -s ' ')"; fi
[ -f "$dir/pins.log" ] && cat "$dir/pins.log"
exit $rc
