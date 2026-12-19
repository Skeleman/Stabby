#!/usr/bin/env bash
# Sweep seed list: sweep-seeds.sh <count> <rotating> <last fixed seed> [YYYY-MM-DD]
# Prints count comma-separated seeds: count - rotating fixed seeds ending at the last fixed seed, then rotating seeds from
# above 1000 that change daily (deterministic from the date, default today), outside every TestSeeds pin range.
n=$1; r=${2:-0}; last=$3; day=${4:-$(date +%F)}
[ "$r" -gt "$n" ] && r=$n
f=$((n - r)); from=$((last - f + 1)); [ $from -lt 1 ] && from=1
d=$(( $(date -u -d "$day" +%s) / 86400 ))
{ [ $f -gt 0 ] && seq $from $((from + f - 1)); for ((i = 0; i < r; i++)); do echo $((1000 + (d * r + i) % 1000000)); done; } | paste -sd, -
