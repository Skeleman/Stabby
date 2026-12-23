#!/usr/bin/env bash
# Usage: footprint-unity.sh [--seed 3] [--sizes 2048,4096] [--top 40] [--table-only]. What Unity holds once the world is settled: bakes each map if it is missing or
# stale, opens one batch editor per size (GameCapture mode footprint) and prints totals, native, managed and GPU rows side by side with their
# growth per 4x map side. Rows go to out/footprint-unity-SEED-SIZE.tsv in the format of the daily footprint history.
# On demand, not in the daily: it needs an editor. Exit 2 when it cannot run (under 10 GB free, more than 2 other batch editors, failed bake or capture).
. "$(dirname "$0")/env.sh"; cd "$ROOT"
seed=3; sizes=2048,4096; top=40; run=1
while [ $# -gt 0 ]; do
  case "$1" in
    --seed) seed="$2"; shift 2 ;;
    --sizes) sizes="$2"; shift 2 ;;
    --top) top="$2"; shift 2 ;;
    --table-only) run=0; shift ;;
    *) echo "unknown argument $1"; exit 2 ;;
  esac
done
[ $run = 1 ] && [ -z "$STABBY_SLOT" ] && exec bash tools/scripts/slot.sh bash tools/scripts/footprint-unity.sh --seed "$seed" --sizes "$sizes" --top "$top"
mkdir -p out/maps out/unity
files=""
for size in ${sizes//,/ }; do
  rows="out/footprint-unity-$seed-$size.tsv"; files="$files,$rows"
  [ $run = 1 ] || continue
  free=$(powershell -NoProfile -Command "[int]((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1024)" 2>/dev/null | tr -d '\r')
  editors=$(powershell -NoProfile -Command "@(Get-CimInstance Win32_Process -Filter \"Name='Unity.exe'\" | ? { \$_.CommandLine -match '-batchmode' -and \$_.CommandLine -notmatch 'AssetImportWorker' }).Count" 2>/dev/null | tr -d '\r')
  [ "${free:-0}" -ge 10240 ] || { echo "footprint-unity: ${free:-?} MB free, needs 10240"; exit 2; }
  [ "${editors:-0}" -le 2 ] || { echo "footprint-unity: $editors batch editors running, at most 2 allowed"; exit 2; }
  rm -f "$rows"
  capture() {
    STABBY_CAPTURE_ONLY=footprint STABBY_SEED="$seed" STABBY_SIZE="$size" timeout 1500 "$UNITY_EXE" -batchmode -projectPath "$(cygpath -w "$ROOT/unity")" \
      -executeMethod Stabby.Game.Editor.GameCapture.Run -logFile "out/unity/footprint-$size.log" > /dev/null 2>&1 &
    local pid=$! last="" now
    while kill -0 $pid 2> /dev/null; do
      sleep 5; now=$(grep -a "GameCapture: footprint" "out/unity/footprint-$size.log" 2> /dev/null | tail -1 | tr -d '\r')
      [ "$now" = "$last" ] || { last=$now; echo "$now"; }
    done
    wait $pid
  }
  echo "footprint-unity: capturing $seed:$size"
  capture; r=$?
  if [ $r = 3 ]; then
    echo "footprint-unity: baking $seed:$size"
    dotnet run -c Release --project tools/Stabby.Cli -- bake --seed "$seed" --size "$size" > "out/unity/footprint-bake-$size.log" 2>&1 || { echo "footprint-unity: bake $seed:$size failed, see out/unity/footprint-bake-$size.log"; exit 2; }
    capture; r=$?
  fi
  [ $r = 0 ] && [ -f "$rows" ] || { echo "footprint-unity: capture $seed:$size failed ($r), see out/unity/footprint-$size.log"; exit 2; }
done
dotnet run -c Release --project tools/Stabby.Cli -- footprint --table "${files#,}" --top "$top"
