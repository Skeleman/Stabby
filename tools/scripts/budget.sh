#!/usr/bin/env bash
# Time budgets (CLAUDE.md rule 14): budget.sh [log dir]. Compares the test and sweep logs a check wrote
# with tools/scripts/time-budget.txt. SLOW line (name, time, budget) at 1.5x a budget or more (unlisted tests: over 10 s). The time is the smaller of processor time
# and wall time, so a busy machine does not count. A test's waits on the world budget gate and on shared worlds, whichever test builds them (WAIT in wait.log), are not counted;
# wall time and waits are shown behind it. Logs without processor time compare the wall time. Always exits 0: over budget never fails a check or blocks a merge; the supervisor cards the fixes.
dir="${1:-out/check}"; map="$(dirname "$0")/time-budget.txt"
{
  [ -f "$dir/test.log" ] && awk -v map="$map" -v waits="$dir/wait.log" '
    BEGIN { while ((getline l < map) > 0) { split(l, f, " "); if (f[1] == "test") b[f[2]] = f[3] }
      while ((getline l < waits) > 0) { split(l, f, " "); any[f[1]] = 1; if (f[3] > most[f[1] f[2]]) most[f[1] f[2]] = f[3] } }
    ($1 == "Passed" || $1 == "Failed") && ($NF == "s]" || $NF == "ms]") {
      n = $2; sub(/\(.*/, "", n); k = split(n, p, "."); n = p[k - 1] "." p[k]; t = 0
      for (i = 3; i < NF; i++) { v = $i; gsub(/\[/, "", v); u = $(i + 1)
        if (u == "m") t += v * 60; else if (u == "s]" || u == "s") t += v; else if (u == "ms]") t += v / 1000 }
      if (t > worst[n]) worst[n] = t
    }
    END {
      for (n in worst) { w = most["WAIT" n]; t = worst[n] - w; if (t < 0) t = 0; if (any["CPU"] && most["CPU" n] < t) t = most["CPU" n]; lim = (n in b) ? b[n] : 10
        if ((n in b) ? t >= 1.5 * lim : t > lim) printf "SLOW test %s: %d s, budget %d s%s, wall %d s%s\n", n, t, lim, (n in b) ? "" : " (unlisted)", worst[n], w ? sprintf(", waited %d s", w) : "" }
    }' "$dir/test.log"
  for size in 256 512; do
    [ -f "$dir/sweep$size.log" ] && awk -v map="$map" -v size="$size" '
      BEGIN { while ((getline l < map) > 0) { split(l, f, " "); if (f[1] == "sweep" && f[2] == size) { med[f[3]] = f[4]; mx[f[3]] = f[5] } } }
      function t(ms) { return ms >= 10000 ? sprintf("%d s", ms / 1000) : sprintf("%.0f ms", ms) }
      $1 == "check" && $2 == "groups:" { ing = 1; next }
      $2 == "median" && (g = (ing ? $1 : ($1 == "checks" ? "checks" : ""))) in med {
        m = $3; x = $6
        for (i = 7; i < NF - 4; i++) if ($i == "processor") { if ($(i + 2) + 0 < m) m = $(i + 2); if ($(i + 5) + 0 < x) x = $(i + 5) }
        if (m >= 1.5 * med[g] || x >= 1.5 * mx[g]) printf "SLOW sweep %s %s: median %s, max %s; budget %s, %s; wall %s, %s\n", size, g, t(m), t(x), t(med[g]), t(mx[g]), t($3), t($6)
      }' "$dir/sweep$size.log"
  done
} | sort > "$dir/budget.out"
cat "$dir/budget.out"
exit 0
