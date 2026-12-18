#!/usr/bin/env bash
log=$1; mode=$2
[ -s "$log" ] || { [ "$mode" = --csv ] && echo "0,0,0"; exit 0; }
awk -v csv="$mode" '
$1 == "hit" { h[$2]++; ht++ }
$1 == "build" { b[$2]++; bt++ }
$1 == "rebuild" { r[$4]++; rt++; ex = ex (ex == "" ? "" : ", ") $3 " " $4 }
$1 == "max" && $2 > mx { mx = $2 }
$1 == "evict-needed" { en++ }
END {
  if (csv == "--csv") { printf "%d,%d,%d\n", ht, bt, rt; exit }
  split("ground rock natural placed", st, " ")
  for (i = 1; i <= 4; i++) s = s sprintf("%s%s %d/%d", i > 1 ? ", " : "", st[i], h[st[i]], b[st[i]])
  printf "stages (hits/builds): %s; builds max %d\n", s, mx
  printf "rebuilds: %d%s; needed worlds evicted: %d\n", rt, rt ? " (" ex ")" : "", en
}' "$log"
