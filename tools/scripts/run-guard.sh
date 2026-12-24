# Sourced by footprint-unity.sh. guard_run PID LOG LIMIT_MB BASIS: follows one Unity capture this shell started, echoes its "GameCapture: footprint"
# lines and stops it, by its own id, when the world is not ready GUARD_READY_S after the first of them, when its private memory passes LIMIT_MB,
# or after GUARD_RUN_S in all. Leaves the reason in guard_why (empty when the run ended by itself) and the highest private memory in guard_peak (MB).
GUARD_READY_S=240; GUARD_RUN_S=1500; GUARD_POLL_S=5
private_mb() { powershell -NoProfile -Command "[int]((Get-Process -Id $1 -ErrorAction SilentlyContinue).PrivateMemorySize64 / 1MB)" 2> /dev/null | tr -d '\r'; }
guard_run() {
  local pid=$1 log=$2 limit=$3 basis=$4 start=$SECONDS asked="" ready="" last="" now mb win
  guard_why=""; guard_peak=0
  while kill -0 "$pid" 2> /dev/null; do
    sleep $GUARD_POLL_S
    now=$(grep -a "GameCapture: footprint" "$log" 2> /dev/null | tail -1 | tr -d '\r')
    [ "$now" = "$last" ] || { last=$now; echo "$now"; }
    [ -n "$now" ] && [ -z "$asked" ] && asked=$SECONDS
    [ -z "$ready" ] && grep -a -q "GameCapture: footprint wait, world ready True\|GameCapture: footprint, world settled" "$log" 2> /dev/null && ready=1
    read -r win 2> /dev/null < "/proc/$pid/winpid"; mb=$(private_mb "$win"); [ "${mb:-0}" -gt $guard_peak ] && guard_peak=$mb
    if [ $guard_peak -gt "$limit" ]; then guard_why="its memory reached $guard_peak MB, over the $limit MB limit ($basis)"
    elif [ -z "$ready" ] && [ -n "$asked" ] && [ $((SECONDS - asked)) -ge $GUARD_READY_S ]; then guard_why="the world was not ready after $GUARD_READY_S s, memory $guard_peak MB"
    elif [ $((SECONDS - start)) -ge $GUARD_RUN_S ]; then guard_why="it ran longer than $GUARD_RUN_S s, memory $guard_peak MB"; fi
    [ -z "$guard_why" ] || { kill -0 "$pid" 2> /dev/null && taskkill //F //T //PID "$win" > /dev/null 2>&1; break; }
  done
  wait "$pid" 2> /dev/null
}
# guard_limit RECORDS KEY RUNS_CSV KIND FREE_MB: "LIMIT_MB BASIS", one and a half times the last good run
guard_limit() {
  local mb basis
  mb=$(awk -F'\t' -v k="$2" '$2 == k { v = $3 } END { print v }' "$1" 2> /dev/null); basis="1.5 x the last good run of this size"
  [ -n "$mb" ] || { mb=$(awk -F, -v k="$4" '($9 == k || index($9, k "+") == 1) && $7 == "0" && $12 != "" { v = $12 } END { if (v) printf "%.0f", v * 1024 }' "$3" 2> /dev/null); basis="1.5 x the last good run of any size, none recorded for this one"; }
  [ -n "$mb" ] && echo "$((mb * 3 / 2)) $basis, $mb MB" || echo "$(($5 / 2)) half of the memory free at the start, no good run recorded"
}
