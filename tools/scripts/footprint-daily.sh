#!/usr/bin/env bash
# Usage: footprint-daily.sh [label]. Runs `stabby footprint` with the built CLI on the worlds below, appends their rows to
# out/footprint-history.tsv (managed rows summed per stored field, last 30 records) and prints its FOOTPRINT lines (rule 15):
# WARN for a row that is new over 64 KB, grew more than 10%, grows with the cells against rule 16 or changed how it grows with map size;
# plain lines for rows that are gone and for feature kinds none of the worlds holds.
# The comparison and the list of fields meant to be dense are in tools/Stabby.Cache/FootprintLog.cs. The first two worlds are one
# seed at two sizes, for the growth. Pick others with `stabby sweep --groups roads --holds file`, which lists the kinds each seed holds.
# Timings and the process working set are recorded but not compared. Always exits 0.
. "$(dirname "$0")/env.sh"; cd "$ROOT"
mkdir -p out
worlds=2:256,2:512,24:256
label="${1:-$(git rev-parse --short HEAD)}"; log=out/footprint-daily.log
rm -f out/footprint-secs
if ! bash tools/scripts/slot.sh bash -c 's=$SECONDS; dotnet run --project tools/Stabby.Cli -c Release --no-build -- footprint --worlds "$1" --jobs 4 --log out/footprint-history.tsv --label "$2"; r=$?; echo $((SECONDS - s)) > out/footprint-secs; exit $r' _ "$worlds" "$label" > "$log" 2>&1; then
  echo "FOOTPRINT WARN: footprint run failed, see $log"; exit 0
fi
grep '^FOOTPRINT' "$log"
took=$(cat out/footprint-secs 2> /dev/null || echo 0); lim=$(awk '$1 == "daily" && $2 == "footprint" { print $3 }' tools/scripts/time-budget.txt)
echo "footprint: $took s"
[ -n "$lim" ] && [ $((2 * took)) -ge $((3 * lim)) ] && echo "SLOW daily footprint: $took s, budget $lim s"
exit 0
