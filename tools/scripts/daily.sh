#!/usr/bin/env bash
# Daily full check of origin/main in its own worktree, sweeping 25 seeds at 256 and 5 at 512, 10 and 2 of them new each day (lane and
# merge checks sweep 6 and 2). Records the last passing commit; on a failure lists the merges since it,
# so the culprit is among them. Appends one
# timing row to stabby-timings.csv and prints a TREND warning for any value 25% over its 7-run median. Records the footprint rows
# (footprint-daily.sh) and prints FOOTPRINT WARN lines that never fail the daily, and one FEATURE WARN line naming features no sweep seed holds,
# except those the 256 and 512 worlds have never held (big), which only a game-size sweep shows.
# Its sweeps write main's violation list (tools/Stabby.Cache/MainList.cs):
# a violation main did not have before fails once, and every known one is listed each day until it is fixed.
# Prints the tidy.sh summary line: merged lane worktrees and branches still on disk, and free space.
. "$(dirname "$0")/env.sh"; cd "$ROOT"
common="$(cd "$(git rev-parse --git-common-dir)" && pwd)"; tree="$common/stabby-daily"; last="$common/stabby-daily-pass"
csv="$common/stabby-timings.csv"
git fetch -q origin
if [ -d "$tree" ]; then git -C "$tree" checkout -q --detach origin/main; else git worktree add -q --detach "$tree" origin/main; fi
sha=$(git -C "$tree" rev-parse --short HEAD)
mkdir -p "$tree/out"
(cd "$tree" && STABBY_JOB_KIND=daily STABBY_SEEDS="25 5" STABBY_ROTATE="10 2" bash tools/scripts/check.sh "" --full --no-unity --probe) | tee "$tree/out/daily.txt"; rc=${PIPESTATUS[0]}
log="$tree/out/check"
missing() { sed -n -E 's/^ *WARN features found in none of [0-9]+ seeds: //p' "$log/sweep$1.log" 2> /dev/null | tr ',' '\n' | sed 's/^ *//' | sort; }
big="cave bridge|crossroads town|hall cave|hall pool|sunken-temple"
gone=$(comm -12 <(missing 256) <(missing 512) | grep -vxE "$big" | paste -sd, -); [ -n "$gone" ] && echo "FEATURE WARN: none of today's sweep seeds holds: $gone"
total=$(sed -n -E 's/^total: ([0-9]+) s$/\1/p' "$tree/out/daily.txt")
tests=$(head -1 "$log/tests.sum" 2> /dev/null | sed -n -E 's/.*, ([0-9]+) s$/\1/p')
slow=$(sed -n -E 's/^slowest: //p' "$log/tests.sum" 2> /dev/null | awk -F', ' '{ for (i = 1; i <= 3; i++) { split($i, a, " "); printf ",%s,%s", a[1], a[2] } }')
[ -n "$slow" ] || slow=",,,,,,"
sweep() { awk '$1 == "checks" && $2 == "median" { printf "%.1f", $3 / 1000 }' "$log/sweep$1.log" 2> /dev/null; }
row="$(date +%F),$sha,$total,$tests$slow,$(sweep 256),$(sweep 512)"
[ -f "$csv" ] || echo "date,sha,total,tests,slow1,slow1_s,slow2,slow2_s,slow3,slow3_s,sweep256,sweep512" > "$csv"
tail -n +2 "$csv" | tail -7 | awk -F, -v row="$row" '
  function med(name, vals, shas, n,   i, j, t, s) {
    for (i = 2; i <= n; i++) for (j = i; j > 1 && vals[j - 1] > vals[j]; j--) { t = vals[j]; vals[j] = vals[j - 1]; vals[j - 1] = t; s = shas[j]; shas[j] = shas[j - 1]; shas[j - 1] = s }
    m = int((n + 1) / 2); if (n > 0 && cur[name] != "" && vals[m] > 0 && cur[name] >= 1.25 * vals[m]) print name, cur[name], vals[m], shas[m]
  }
  { r[NR] = $0 }
  END {
    split(row, c, ","); cur["total"] = c[3]; cur["tests"] = c[4]; cur["sweep256"] = c[11]; cur["sweep512"] = c[12]
    col["total"] = 3; col["tests"] = 4; col["sweep256"] = 11; col["sweep512"] = 12
    for (k in col) { n = 0; delete v; delete h
      for (i = 1; i <= NR; i++) { split(r[i], f, ","); if (f[col[k]] != "") { n++; v[n] = f[col[k]] + 0; h[n] = f[2] } }
      med(k, v, h, n) }
    for (s = 5; s <= 9; s += 2) { name = c[s]; if (name == "") continue; cur[name] = c[s + 1]; n = 0; delete v; delete h
      for (i = 1; i <= NR; i++) { split(r[i], f, ","); for (j = 5; j <= 9; j += 2) if (f[j] == name) { n++; v[n] = f[j + 1] + 0; h[n] = f[2] } }
      med(name, v, h, n) }
  }' | while read -r name now was from; do
  echo "TREND $name: $now s, median of the last 7 runs $was s (run $from); merges since $from:"
  git log --oneline --merges --first-parent "$from..$sha" | head -15
done
echo "$row" >> "$csv"
awk -F, -v ram="$(awk '/^MemTotal/ { print $2 / 1048576 }' /proc/meminfo)" -v f="${STABBY_SLOT_HEADROOM:-0.1}" '$10 != "" { k = $9; sub(/:.*/, "", k); p[k, n[k]++ % 5] = $10 }
  END { for (k in n) { m = 0; for (i = 0; i < 5; i++) if (p[k, i] + 0 > m) m = p[k, i] + 0; line = line (line ? ", " : "") k " " m " GB"
      if (k != "merge" && k != "alone" && m > top) { top = m; tk = k } }
    printf "headroom: recent peaks %s on %.0f GB RAM\n", line ? line : "none recorded", ram
    if (2 * top + ram * f > ram) printf "HEADROOM WARN: two %s jobs (2 x %.1f GB) plus %.1f GB headroom exceed %.0f GB RAM; adjust the slot rule or test memory\n", tk, top, ram * f, ram }' "$common/stabby-checks.csv"
[ -f "$tree/tools/Stabby.Cache/MainList.cs" ] && (cd "$tree" && bash tools/scripts/slot.sh dotnet run --project tools/Stabby.Cli -c Release --no-build -- known --refresh 1)
[ -f "$tree/tools/scripts/footprint-daily.sh" ] && (cd "$tree" && bash tools/scripts/footprint-daily.sh "$sha")
[ -f "$tree/tools/scripts/tidy.sh" ] && bash "$tree/tools/scripts/tidy.sh" | tail -1
case "$(gh run list -b main -L 1 --json conclusion -q '.[0].conclusion' 2> /dev/null)" in cancelled) echo "ci: ci-cancelled" ;; failure) echo "ci: world-check" ;; esac
if [ $rc = 0 ]; then echo "$sha" > "$last"; echo "DAILY PASS $sha"
else
  echo "DAILY FAILED $sha ($(sed -n 's/^class: //p' "$tree/out/daily.txt" | tail -1)); merges since the last pass ($(cat "$last" 2> /dev/null || echo none)):"
  [ -f "$last" ] && git log --oneline --merges "$(cat "$last")..$sha" | head -30
  exit 1
fi
