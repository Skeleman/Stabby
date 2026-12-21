#!/usr/bin/env bash
# Usage: footprint-daily.sh [label]. Runs `stabby footprint` on the daily world (seed 3 at 512) with the built CLI, appends its rows to
# out/footprint-history.tsv (managed rows summed per stored field) and prints a FOOTPRINT WARN line for each row that grew more than 10% since the previous record (rule 15).
# Work counts warn on any rise over 10% or from 0. Rows under 64 KB, timings and the process working set are recorded but not
# compared. Keeps the last 30 records. Always exits 0.
. "$(dirname "$0")/env.sh"; cd "$ROOT"
mkdir -p out
hist=out/footprint-history.tsv; now=out/footprint-now.tsv; label="${1:-$(git rev-parse --short HEAD)}"
rm -f "$now" out/footprint-secs
if ! bash tools/scripts/slot.sh bash -c 's=$SECONDS; dotnet run --project tools/Stabby.Cli -c Release --no-build -- footprint --seed 3 --sizes 512 --top 0 --rows "$1.raw"; r=$?; echo $((SECONDS - s)) > out/footprint-secs; exit $r' _ "$now" > out/footprint-daily.log 2>&1 || [ ! -s "$now.raw" ]; then
  echo "FOOTPRINT WARN: footprint run failed, see out/footprint-daily.log"; exit 0
fi
awk -F'\t' 'BEGIN { OFS = "\t" } $2 == "managed" && split($3, w, " ") == 2 { split(w[2], p, "."); k = $1 OFS $2 OFS w[1] " " p[1] "." p[2]; if (!(k in sum)) order[++n] = k; sum[k] += $4; next }
  { print } END { for (i = 1; i <= n; i++) print order[i], sum[order[i]] }' "$now.raw" > "$now" && rm -f "$now.raw"
prev=$(tail -n 1 "$hist" 2> /dev/null | cut -f1)
if [ -n "$prev" ]; then
  awk -F'\t' -v prev="$prev" -v min=65536 '
    FILENAME != ARGV[2] { if ($1 == prev) old[$2 "\t" $3 "\t" $4] = $5; next }
    { key = $1 "\t" $2 "\t" $3; cur = $4 + 0
      if ($2 == "time" || $2 == "process" || !(key in old)) next
      was = old[key] + 0
      if ($2 == "work" && was == 0 && cur > 0) { printf "FOOTPRINT WARN: %s %s at %s went from 0 to %d\n", $2, $3, $1, cur; next }
      if ($2 != "work" && cur < min) next
      if (was > 0 && cur > 1.1 * was) printf "FOOTPRINT WARN: %s %s at %s grew %.0f%% (%d -> %d)\n", $2, $3, $1, 100 * (cur - was) / was, was, cur }
  ' "$hist" "$now"
fi
stamp="$(date +%F)-$label"
awk -F'\t' -v s="$stamp" 'BEGIN { OFS = "\t" } { print s, $0 }' "$now" >> "$hist"
keep=$(cut -f1 "$hist" | uniq | tail -n 30 | head -1)
awk -F'\t' -v k="$keep" '$1 == k { on = 1 } on' "$hist" > "$hist.tmp" && mv "$hist.tmp" "$hist"
took=$(cat out/footprint-secs 2> /dev/null || echo 0); lim=$(awk '$1 == "daily" && $2 == "footprint" { print $3 }' tools/scripts/time-budget.txt)
echo "footprint: $(wc -l < "$now") rows recorded as $stamp in $hist, compared with ${prev:-nothing}, $took s"
[ -n "$lim" ] && [ $((2 * took)) -ge $((3 * lim)) ] && echo "SLOW daily footprint: $took s, budget $lim s"
exit 0
