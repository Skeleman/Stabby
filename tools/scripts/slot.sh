#!/usr/bin/env bash
alone=0; [ "$1" = --alone ] && { alone=1; shift; }
[ $# = 0 ] && { echo "usage: slot.sh [--alone] <command...>  (runs a heavy command in a check slot; --alone waits until no slot is held)"; exit 2; }
[ -n "$STABBY_SLOT" ] && exec "$@"
. "$(dirname "$0")/env.sh"
say() { echo "$*" >&2; }
common="$(cd "$(git rev-parse --git-common-dir)" && pwd)"; merge=$alone; mode=adhoc; [ $alone = 1 ] && mode=alone
case " ${*,,} " in *capture*) kind=capture ;; *bake*) kind=bake ;; *) kind=$mode ;; esac; kind=${STABBY_JOB_KIND:-$kind}
row() { echo "$(date '+%F %T'),$(git branch --show-current),$mode,0,$1,$2,$3,$4,$kind,$(peak_gb)" >> "$common/stabby-checks.csv"; }
. "$(dirname "$0")/slot-lock.sh"
take_slot || { row $((SECONDS - t_wait)) 0 1 lock; exit 1; }
trap free_slot EXIT; trap 'exit 130' INT TERM
t0=$SECONDS; name=$(basename "$1" | tr -d ',')
STABBY_SLOT=1 DOTNET_GCHeapHardLimit=$(printf 0x%x $(( ${STABBY_TEST_HEAP_GB:-24} << 30 ))) DOTNET_GCConserveMemory=${DOTNET_GCConserveMemory:-5} "$@"; rc=$?
row $((t0 - t_wait)) $((SECONDS - t0)) $([ $rc = 0 ] && echo 0 || echo 1) "$([ $rc = 0 ] || echo "$name")"
exit $rc
