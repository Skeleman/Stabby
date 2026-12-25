#!/usr/bin/env bash
alone=0; case "$1" in --alone=frame|--alone=gpu) alone=1; shift ;; --alone*|--help|-h) set -- ;; esac
[ $# = 0 ] && { echo "usage: slot.sh [--alone=frame|--alone=gpu] <command...>  (runs a heavy command in a check slot; --alone waits until no slot is held and holds later jobs back, so it is only for frame time and GPU timing; pictures, tests and the CPU time of a .NET run go in a plain slot)"; exit 2; }
[ -n "$STABBY_SLOT" ] && exec "$@"
. "$(dirname "$0")/env.sh"
say() { echo "$*" >&2; }
common="$(cd "$(git rev-parse --git-common-dir)" && pwd)"; merge=0; mode=adhoc; [ $alone = 1 ] && mode=alone
case " ${*,,} " in *capture*) kind=capture ;; *bake*) kind=bake ;; *" test "*--filter*) kind=$mode-test-filter ;; *" test "*) kind=$mode-test ;; *sweep*) kind=$mode-sweep ;; *) kind=$mode ;; esac; kind=${STABBY_JOB_KIND:-$kind}
detail() {
  local a was="" out="" name=""; set -f
  for a in $*; do
    case "$was" in --filter|--size|--sizes|-executeMethod) out+="+${a##*.Editor.}" ;; --seeds) out+="+$(tr ',' '\n' <<< "$a" | grep -c .)seeds" ;; --|*.dll|[Dd]otnet) case "$a" in -*|*.dll|run|test) ;; *) out+="+$a" ;; esac ;; esac
    case "$a" in --filter=*|--size=*|--sizes=*) out+="+${a#*=}" ;; *.sh|*.py) a=${a//\\//}; case "$name" in *.sh|*.py) ;; *) name=${a%/*}; name=${name##*/}/${a##*/} ;; esac ;; esac
    [ -n "$name" ] || { name=${a##*[/\\]}; name=${name%.exe}; }
    was=$a
  done
  [ -n "$out" ] && case "$name" in *.sh|*.py) name+=$out ;; *) name=${out#+} ;; esac
  tr -c 'A-Za-z0-9_=~!.|&()+/\n-' '_' <<< "$name" | head -1 | cut -c1-90
}
kind=$kind:$(detail "$@")
row() { rowed=1; echo "$(date '+%F %T'),$(git branch --show-current),$mode,0,$1,$2,$3,$4,$kind,$(peak_gb),$5,$(peak_gb cpeak),,,,,$(cores_used)" >> "$common/stabby-checks.csv"; }
. "$(dirname "$0")/slot-lock.sh"
take_slot || { row $((SECONDS - t_wait)) 0 1 lock infra; exit 1; }
trap '[ -z "$rowed" ] && row $((${t0:-$SECONDS} - t_wait)) $((SECONDS - ${t0:-$SECONDS})) 1 killed infra; free_slot; rm -f "$hf"' EXIT; trap 'exit 130' INT TERM
t0=$SECONDS; name=$(basename "$1" | tr -d ',')
log="$lock/out.log"; : > "$log"; hf="$common/stabby-hang.$BASHPID"; rm -f "$hf"
STABBY_SLOT=1 DOTNET_GCHeapHardLimit=$(printf 0x%x $(( ${STABBY_TEST_HEAP_GB:-24} << 30 ))) DOTNET_GCConserveMemory=${DOTNET_GCConserveMemory:-5} "$@" <&0 > >(tee -a "$log") 2> >(tee -a "$log" >&2) & HANG_CHILD=$!
ulog=$(log_file "$@"); hang_guard "$hf" "$log" ${ulog:+"$ulog"} & hg=$!
wait $HANG_CHILD; rc=$?; why=""
if [ -f "$hf" ]; then wait $hg; read -r why < "$hf"; why=${why%%,*}; say "slot: $(cat "$hf"), stopped the job"; rc=${rc/#0/1}; else kill $hg 2> /dev/null; sleep 0.3; fi
[ $rc -ge 128 ] && [ -z "$why" ] && why=killed
cls=$([ $rc = 0 ] || fail_class 1 "$why" "$log")
row $((t0 - t_wait)) $((SECONDS - t0)) $([ $rc = 0 ] && echo 0 || echo 1) "$([ $rc = 0 ] || echo "${why:+$why }$name")" "$cls"
exit $rc
