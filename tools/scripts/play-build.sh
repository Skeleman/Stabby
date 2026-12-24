#!/usr/bin/env bash
# Self-contained playtest build in play/: exe in play/game, a snapshot of content/ and a baked map beside it.
# STABBY_DEV=1 makes a Development build the profiler can attach to; add STABBY_PROFILER_CONNECT=1 to make it auto-connect (it then waits for this PC's editor).
. "$(dirname "$0")/env.sh"; cd "$ROOT"; set -e; mkdir -p out/unity
dotnet build -c Release -v q > out/unity/play-build.log 2>&1
rm -rf play; mkdir -p play/out/maps
size=$(sed -n -E 's/.*const int GameSize = ([0-9]+);.*/\1/p' src/Stabby.World/WorldConfig.cs)
dotnet run --project tools/Stabby.Cli -c Release --no-build -- bake --seed 3 --size $size --known 0 --out play/out/maps/seed3-$size.stabbymap | grep "^seed "
cp -r content play/content
log=out/unity/build.log; rm -f $log; size=0; told=$SECONDS
"$UNITY_EXE" -batchmode -projectPath unity -executeMethod Stabby.Game.Editor.BuildGame.Windows -logFile $log > /dev/null 2>&1 & pid=$!
while kill -0 $pid 2> /dev/null; do
  sleep 5; now=$(stat -c %s $log 2> /dev/null || echo 0)
  if [ $now != $size ] && [ $((SECONDS - told)) -ge 30 ]; then size=$now; told=$SECONDS; echo "play-build: build log at $((now / 1024)) KB"; fi
done
wait $pid
grep "\[BuildGame\]" $log | tail -1
printf '@echo off\r\nset STABBY_CREATURE_PATH=entities\r\nstart "" "%%~dp0game\Stabby.exe"\r\n' > play/Stabby-entity-creatures.bat
