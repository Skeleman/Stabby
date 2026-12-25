#!/usr/bin/env bash
# Usage: . trend.sh; trend LABEL ROW SHA SPEC... < earlier rows
# Compares the current csv ROW with the median of the earlier rows on stdin (the caller picks which, usually the last 7). The sha is column 2 of both.
# A SPEC is NAME=COL@RISE:UNIT, one value column, warning at RISE (0.1 = 10 %) over the median, or at any rise for 0; or pairs=COL@RISE:UNIT, three
# name,value column pairs from COL, each compared with the earlier rows that held the same name. TREND_MIN (default 1) is how many earlier rows are needed.
# Prints one TREND line per warning, with the merges since the median run. Always exits 0.
trend_merges() { git log --oneline --merges --first-parent "$1..$2" 2> /dev/null | head -15; }
trend() {
  local label=$1 row=$2 sha=$3 name now was from unit n; shift 3
  awk -F, -v row="$row" -v spec="$*" -v min="${TREND_MIN:-1}" '
    function check(name, cur, thr, unit, n,   i, j, t, m) {
      if (n < min || cur == "") return
      for (i = 2; i <= n; i++) for (j = i; j > 1 && v[j - 1] > v[j]; j--) { t = v[j]; v[j] = v[j - 1]; v[j - 1] = t; t = h[j]; h[j] = h[j - 1]; h[j - 1] = t }
      m = int((n + 1) / 2)
      if (thr == 0 ? cur + 0 > v[m] : v[m] > 0 && cur + 0 >= (1 + thr) * v[m]) printf "%s\t%s\t%s\t%s\t%s\t%d\n", name, cur, v[m], h[m], unit == "" ? "-" : unit, n
    }
    { r[NR] = $0 }
    END {
      split(row, c, ","); k = split(spec, sp, " ")
      for (s = 1; s <= k; s++) {
        split(sp[s], a, /[=@:]/); col = a[2] + 0
        if (a[1] == "pairs") {
          for (p = col; p < col + 6; p += 2) { if (c[p] == "") continue; n = 0; split("", v); split("", h)
            for (i = 1; i <= NR; i++) { split(r[i], f, ","); for (j = col; j < col + 6; j += 2) if (f[j] == c[p]) { n++; v[n] = f[j + 1] + 0; h[n] = f[2] } }
            check(c[p], c[p + 1], a[3] + 0, a[4], n) }
        } else {
          n = 0; split("", v); split("", h)
          for (i = 1; i <= NR; i++) { split(r[i], f, ","); if (f[col] != "") { n++; v[n] = f[col] + 0; h[n] = f[2] } }
          check(a[1], c[col], a[3] + 0, a[4], n)
        }
      }
    }' | while IFS=$'\t' read -r name now was from unit n; do
    [ "$unit" = - ] && unit=""
    echo "TREND ${label:+$label }$name: $now${unit:+ $unit}, median of the last $n runs $was${unit:+ $unit} (run $from); merges since $from:"
    trend_merges "$from" "$sha"
  done
}
