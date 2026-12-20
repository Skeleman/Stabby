#!/usr/bin/env bash
# Keeps one check run's evidence under <git-common-dir>/stabby-check-runs/<time>-<branch>-<pid>: run.txt (the stabby-checks.csv
# row, tree, HEAD), classes.txt (fail-classes.sh lines), summary.txt (the step summaries), cause.txt (hang or slot-cut cause) and
# tests.trx.gz. Only files written since <check-dir>/start are kept, so a step that never ran leaves nothing stale behind.
# Keeps the newest STABBY_CHECK_RUNS_KEEP (200) runs and none older than STABBY_CHECK_RUNS_DAYS (14) days.
# Usage: check-archive.sh <check-dir> "<csv row>" "<failed steps>" <fail 0|1>
dir=$1; line=$2; failed=$3; fail=$4
here="$(cd "$(dirname "$0")" && pwd)"
tree="$(cd "$dir/../.." 2> /dev/null && pwd)" || exit 0
common="$(cd "$(git -C "$tree" rev-parse --git-common-dir)" 2> /dev/null && pwd)" || exit 0
[ -n "$common" ] || exit 0
runs="$common/stabby-check-runs"; br=$(git -C "$tree" branch --show-current 2> /dev/null)
out="$runs/$(date +%Y%m%d-%H%M%S)-${br//\//-}-$$"; mkdir -p "$out" || exit 0
fresh() { [ -f "$1" ] && { [ ! -f "$dir/start" ] || [ "$1" -nt "$dir/start" ]; }; }
{ echo "$line"; echo "tree: $tree"; echo "head: $(git -C "$tree" rev-parse --short HEAD 2> /dev/null)"; echo "failed:${failed:- none}"; } > "$out/run.txt"
[ "$fail" = 1 ] && bash "$here/fail-classes.sh" "$dir" "$failed" > "$out/classes.txt" 2> /dev/null
for p in pins tests sweep256 sweep512 unity; do fresh "$dir/$p.sum" && cat "$dir/$p.sum"; done > "$out/summary.txt"
for f in hang cut; do fresh "$dir/$f" && { echo "$f:"; cat "$dir/$f"; }; done > "$out/cause.txt"
fresh "$dir/tests.trx" && gzip -c "$dir/tests.trx" > "$out/tests.trx.gz"
fresh "$dir/build.log" && [[ " $failed " == *" build "* ]] && tail -40 "$dir/build.log" > "$out/build-tail.txt"
find "$out" -type f -empty -delete
find "$runs" -mindepth 1 -maxdepth 1 -type d -mtime +"${STABBY_CHECK_RUNS_DAYS:-14}" -exec rm -rf {} + 2> /dev/null
ls -1d "$runs"/*/ 2> /dev/null | sort -r | tail -n +"$(( ${STABBY_CHECK_RUNS_KEEP:-200} + 1 ))" | xargs -r rm -rf
exit 0
