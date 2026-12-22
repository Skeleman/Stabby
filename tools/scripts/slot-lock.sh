procs() {
  STABBY_ROOT="$(cygpath -w "$2")" STABBY_ARG="$3" powershell -NoProfile -NonInteractive -EncodedCommand "$(printf '%s' "$1" | iconv -f UTF-8 -t UTF-16LE | base64 -w0)" 2> /dev/null | tr -d '\r'
}
ps_ours='function Ours($p, $re) { $p -and $p.Name -match $re -and $p.CommandLine -and $p.CommandLine.Replace("/", "\").ToLower().Contains($env:STABBY_ROOT.ToLower() + "\") }
$re = "^(Stabby\.Cli|testhost|dotnet|Unity)\.exe$"'
ps_reap="$ps_ours"'
foreach ($l in Get-Content $env:STABBY_ARG) { $id, $name = $l -split " "
  $p = Get-CimInstance Win32_Process -Filter ("ProcessId=" + $id)
  if ((Ours $p $re) -and $p.Name -eq $name) { Stop-Process -Id $id -Force; $name + " " + $id } }'
ps_record="$ps_ours"'
$a = $env:STABBY_ARG -split " "; $skip = [int]$a[1]; $cpu = [long]0; $mem = [long]0; $priv = [long]0
$all = Get-CimInstance Win32_Process -Property ProcessId,ParentProcessId,Name,CommandLine,KernelModeTime,UserModeTime,WorkingSetSize,PrivatePageCount; $todo = @([int]$a[0]); $seen = @{}
foreach ($p in $all) { if ($p.ProcessId -eq $todo[0]) { $cpu += [long](($p.KernelModeTime + $p.UserModeTime) / 10000); $mem += [long]$p.WorkingSetSize; $priv += [long]$p.PrivatePageCount } }
while ($todo.Count) { $next = @(); foreach ($p in $all) { if ($todo -contains $p.ParentProcessId -and -not $seen[$p.ProcessId] -and $p.ProcessId -ne $skip) {
  $seen[$p.ProcessId] = 1; $next += $p.ProcessId; $cpu += [long](($p.KernelModeTime + $p.UserModeTime) / 10000); $mem += [long]$p.WorkingSetSize; $priv += [long]$p.PrivatePageCount
  if (Ours $p $re) { [string]$p.ProcessId + " " + $p.Name } } }; $todo = $next }
"cpu " + $cpu; "mem " + $mem; "priv " + $priv'
slog() { echo "$(date '+%F %T') $*" >> "$common/stabby-slot.log"; }
reap() {
  [ -s "$1/pids" ] || return 0
  local gone; gone=$(procs "$ps_reap" "$2" "$(cygpath -w "$1/pids")" | paste -sd, - | sed 's/,/, /g')
  [ -n "$gone" ] && say "lock: stopped processes of the stalled or dead check in $2: $gone"
  return 0
}
record() {
  local me rec pp op sl="" out c m v pk=0 vk=0 ref=-1 prog thrash=$(( ${STABBY_TEST_HEAP_GB:-24} * 966367641 )); me=$(cat /proc/$owner/winpid); rec=$(cat /proc/$BASHPID/winpid); prog=$(date +%s)
  trap 'kill $sl 2> /dev/null; exit 0' TERM
  while [ -d "$lock" ] && read -r pp < /proc/$BASHPID/ppid && [ "$pp" = $owner ] && read -r op _ < "$lock/owner" && [ "$op" = $owner ]; do
    out=$(procs "$ps_record" "$ROOT" "$me $rec"); c=$(sed -n 's/^cpu //p' <<< "$out"); m=$(sed -n 's/^mem //p' <<< "$out"); v=$(sed -n 's/^priv //p' <<< "$out")
    [ -n "$v" ] && [ "$v" -gt $vk ] && vk=$v && echo $vk > "$lock/cpeak"
    [ -n "$m" ] && { echo "$m" > "$lock/mem"; [ "$m" -gt $pk ] && pk=$m && echo $pk > "$lock/peak"; }
    [ -n "$v" ] && [ "$v" -ge $thrash ] && c=$ref
    if [ -z "$c" ] || [ $ref -lt 0 ] || [ $((c - ref)) -ge 1000 ] || [ $((ref - c)) -ge 1000 ]; then ref=${c:-$ref}; prog=$(date +%s); fi
    echo "$(date +%s) ${c:-0} $prog" > "$lock/beat.new" && mv -f "$lock/beat.new" "$lock/beat" 2> /dev/null
    grep -v -E '^(cpu|mem|priv) ' <<< "$out" | cat - "$lock/pids" 2> /dev/null | grep . | sort -u > "$lock/pids.new" && mv "$lock/pids.new" "$lock/pids" 2> /dev/null
    sleep 15 & sl=$!; wait $sl
  done
}
hang_guard() { # hang_guard <hang-file> <logs...>: logs growing is progress; none for STABBY_HANG_SEC fails as hang, stopping HANG_CHILD and recorded processes
  local hf=$1 last="" sig idle=$SECONDS; shift
  while sleep ${STABBY_HANG_POLL:-15} && [ -d "$lock" ]; do
    sig=$(stat -c %s "$@" 2> /dev/null | paste -sd, -)
    if [ "$sig" != "$last" ]; then last=$sig; idle=$SECONDS; touch "$lock/progress"
    elif [ $((SECONDS - idle)) -ge ${STABBY_HANG_SEC:-900} ]; then
      { echo "no log output for $((SECONDS - idle)) s; $(snapshot "$lock")"; for f; do [ -s "$f" ] && echo "${f##*/}: $(tail -1 "$f" | tr -d '\r' | cut -c1-200)"; done; } > "$hf"; [ -n "$HANG_CHILD" ] && kill "$HANG_CHILD" 2> /dev/null; reap "$lock" "$ROOT"; return 0; fi
  done
}
free_kb() {
  [ -n "$STABBY_CHECK_FREE_GB" ] && { awk -v g="$STABBY_CHECK_FREE_GB" 'BEGIN { print int(g * 1048576) }'; return; }
  local c; c=$(powershell -NoProfile -NonInteractive -Command '(Get-CimInstance Win32_OperatingSystem).FreeVirtualMemory' 2> /dev/null | tr -d '\r')
  awk -v c="$c" '/^MemFree/ { f = $2 } END { print (c ~ /^[0-9]+$/ && c + 0 < f) ? c + 0 : f + 0 }' /proc/meminfo
}
free_gb() { awk -v k="$(free_kb)" 'BEGIN { print int(k / 1048576) }'; }
ram_gb() { awk '/^MemTotal/ { printf "%.1f", $2 / 1048576 }' /proc/meminfo; }
headroom=$(awk -v r="$(ram_gb)" -v f="${STABBY_SLOT_HEADROOM:-0.1}" 'BEGIN { printf "%.1f", r * f }')
kind_peak() { [ -n "$1" ] && awk -F, -v k="$1" '$9 == k && $10 != "" { p[n++ % 5] = $10 } END { for (i in p) if (p[i] + 0 > m) m = p[i] + 0; if (n) print m }' "$common/stabby-checks.csv" 2> /dev/null; }
peak_gb() { local b=""; [ -n "$lock" ] && read -r b 2> /dev/null < "$lock/${1:-peak}"; [ -n "$b" ] && awk -v b="$b" 'BEGIN { printf "%.1f", b / 1073741824 }'; }
infra_re='Test Run Aborted|OutOfMemoryException|being used by another process|MSB302[17]|paging file is too small|: error (CS|NETSDK|MSB)[0-9]+'
fail_class() { local fail=$1 why=" $2 "; shift 2; [ "$fail" = 0 ] && return 0
  if [[ "$why" == *" lock "* || "$why" == *" killed "* || "$why" == *" hang "* ]] || grep -q -s -E "$infra_re" "$@"; then echo infra; else echo world-check; fi; }
snapshot() {
  local f v out=""; for f in mem peak cpeak; do v=""; read -r v 2> /dev/null < "$1/$f"; out+="$f $(awk -v b="$v" 'BEGIN { if (b == "") printf "?"; else printf "%.1f", b / 1073741824 }') GB, "; done
  echo "${out}free $(free_gb) GB, procs $(cut -d' ' -f2 "$1/pids" 2> /dev/null | sort | uniq -c | awk '{ printf "%s%s x%s", s, $2, $1; s = " " }')"
}
cut_cause() { [ -n "$otree" ] && [ -d "$otree/out/check" ] && echo "$(date +%T) slot ${1##*/} cut by ${ROOT##*/}: $2; $(snapshot "$1")" >> "$otree/out/check/cut"; return 0; }
dead_row() {
  local k="" b="" br r; read -r k 2> /dev/null < "$1/kind"; read -r b 2> /dev/null < "$1/peak"; br=$(git -C "$otree" branch --show-current 2> /dev/null)
  r="$(date '+%F %T'),$br,$omode,0,0,$age,1,killed,$k,$([ -n "$b" ] && awk -v b="$b" 'BEGIN { printf "%.1f", b / 1073741824 }'),infra,"
  echo "$r" >> "$common/stabby-checks.csv"
  cut_cause "$1" "its job is gone"
  case "$k" in check*|merge*) [ -d "$otree/out/check" ] && bash "$ROOT/tools/scripts/check-archive.sh" "$otree/out/check" "$r" killed 1;; esac
}
beat_max=${STABBY_SLOT_BEAT:-180}; idle_max=${STABBY_SLOT_IDLE:-900}
drop() {
  local o="" t="$1.drop$BASHPID"; read -r o 2> /dev/null < "$1/owner"; [ "$o" = "$oline" ] || return 0
  slog cut "${1##*/}" "$otree" "$omode" "$opid" "$2"
  [ "$2" = "its job is gone" ] || cut_cause "$1" "$2"
  [ -n "$opid" ] && say "lock: freed ${1##*/} held by ${otree##*/} ($omode, pid $opid, $(( age / 60 )) min): $2"
  mv "$1" "$t" 2> /dev/null && rm -rf "$t" || rm -rf "$1"
}
held() {
  local oline="" opid="" ostart="" otree="" omode="" okind="" omem="" kp bt="" bc="" bp="" pm now age=0 stall=""
  read -r oline 2> /dev/null < "$1/owner"; read -r opid ostart otree omode <<< "$oline"; read -r okind 2> /dev/null < "$1/kind"
  now=$(date +%s)
  if [ -z "$ostart" ]; then [ -n "$(find "$1" -maxdepth 0 -mmin +2 2> /dev/null)" ] && { drop "$1" "no owner"; return 1; }
  else
    age=$((now - ostart))
    if ! kill -0 "$opid" 2> /dev/null; then reap "$1" "$otree"; dead_row "$1"; drop "$1" "its job is gone"; return 1; fi
    if [ -n "$okind" ]; then
      read -r bt bc bp 2> /dev/null < "$1/beat"; pm=$(stat -c %Y "$1/progress" 2> /dev/null); [ -n "$bp" ] && [ "${pm:-0}" -gt "$bp" ] && bp=$pm
      if [ -z "$bp" ]; then [ $age -gt $beat_max ] && stall="no heartbeat"
      elif [ $((now - bt)) -gt $beat_max ]; then stall="no heartbeat for $((now - bt)) s"
      elif [ $((now - bp)) -gt $idle_max ]; then stall="no CPU progress for $(( (now - bp) / 60 )) min"; fi
      [ -n "$stall" ] && { reap "$1" "$otree"; drop "$1" "$stall"; return 1; }
    fi
  fi
  owners+=" ${otree:-another-tree}"; holders+="${holders:+, }${otree##*/} (${omode:-?}, pid ${opid:-?}, $(( age / 60 )) min)"
  read -r okind 2> /dev/null < "$1/kind"; read -r omem 2> /dev/null < "$1/mem"; kp=""; read -r kp 2> /dev/null < "$1/need"; [ -n "$kp" ] || kp=$(kind_peak "$okind")
  if [ -z "$kp" ]; then nohist=1; else grow=$(awk -v g="$grow" -v p="$kp" -v m="${omem:-0}" 'BEGIN { d = p - m / 1073741824; printf "%.1f", g + (d > 0 ? d : 0) }'); fi
  case "$omode" in merge) mheld+=" merge check in $otree" ;; alone) mheld+=" alone job in $otree" ;; esac
  return 0
}
mwait="$common/stabby-check.merge-wait"
rm_mwait() { local wpid=""; read -r wpid _ 2> /dev/null < "$mwait"; [ "$wpid" = $owner ] && rm -f "$mwait"; return 0; }
waiting_merge() {
  local wpid="" wtree="" wmode=""; read -r wpid wtree wmode 2> /dev/null < "$mwait"
  [ -n "$wpid" ] && [ "$wpid" != $owner ] && kill -0 "$wpid" 2> /dev/null && [ -n "$(find "$mwait" -mmin -2 2> /dev/null)" ] &&
    echo "$([ "$wmode" = alone ] && echo "alone job" || echo "merge check") waiting in $wtree"
}
slots=("$common/stabby-check.lock" "$common/stabby-check.lock2" "$common/stabby-check.lock3"); slots=("${slots[@]:0:${STABBY_CHECK_SLOTS:-2}}")
minfree=${STABBY_CHECK_MIN_FREE_GB:-12}; lock=""; why=""
heap_full=${STABBY_TEST_HEAP_GB:-24}; heap_floor=${STABBY_CHECK_HEAP_FLOOR_GB:-8}; heap_rest=${STABBY_CHECK_REST_GB:-2}; heap=$heap_full; reduced=0; need=""
fit_mode() {
  local f; f=$(awk -v k="$(free_kb)" 'BEGIN { printf "%.1f", k / 1048576 }'); freegb=$f
  if [ -z "$mine" ] || awk -v f="$f" -v p="$mine" -v g="$grow" -v h="$headroom" 'BEGIN { exit !(f >= p + g + h) }'; then
    heap=$heap_full; reduced=0; need=$mine; fullneed=""; return 0
  fi
  fullneed=$(awk -v p="$mine" -v g="$grow" -v h="$headroom" 'BEGIN { printf "%.1f", p + g + h }')
  heap=$(awk -v f="$f" -v g="$grow" -v h="$headroom" -v r="$heap_rest" -v c="$heap_full" 'BEGIN { x = int(f - g - h - r); print (x > c ? c : x) }')
  reduced=1; need=$((heap + heap_rest))
  [ "$heap" -ge "$heap_floor" ] && return 0
  why="for $(awk -v a=$((heap_floor + heap_rest)) -v g="$grow" -v h="$headroom" 'BEGIN { printf "%.1f", a + g + h }') GB free to run reduced (heap floor $heap_floor + rest $heap_rest + running jobs' remaining growth $grow + headroom $headroom; full speed needs $fullneed), $f GB free${owners:+ beside the checks in$owners}"
  return 1
}
take_slot() {
  local n s need total mine; t_wait=$SECONDS; told=0; owner=$BASHPID; mine=$(kind_peak "$kind")
  while :; do
    owners=""; holders=""; mheld=""; grow=0; nohist=0; wm=""; [ $merge = 0 ] && wm=$(waiting_merge); n=0
    for s in "${slots[@]}"; do [ -d "$s" ] && held "$s" && n=$((n + 1)); done
    for s in "${slots[@]}"; do [ -d "$s" ] || break; done
    if [[ "$owners " == *" $ROOT "* ]]; then why="for the check in this tree"
    elif [ -n "$mheld" ]; then why="for the$mheld, which runs alone"
    elif [ "$mode" = alone ] && [ -n "$owners" ]; then why="for the checks in${owners} to finish, to run alone"
    elif [ -n "$wm" ]; then why="for the $wm"
    elif [ $n -ge ${#slots[@]} ]; then why="for the checks in${owners}"
    elif [ $n -ge 1 ] && { [ $nohist = 1 ] || [ -z "$mine" ]; } && [ "$(free_gb)" -lt "$minfree" ]; then why="for $minfree GB free to run beside the checks in${owners} (no peak history)"
    elif [ -n "$scale" ] && ! fit_mode; then :
    elif [ -z "$scale" ] && [ $n -ge 1 ] && [ $nohist = 0 ] && [ -n "$mine" ] && total=$(awk -v a="$mine" -v b="$grow" -v h="$headroom" 'BEGIN { printf "%.1f", a + b + h }') &&
      awk -v f="$(free_kb)" -v n="$total" 'BEGIN { exit !(f / 1048576 < n) }'; then
      why="for $total GB free physical and commit ($kind peak $mine + running jobs' remaining growth $grow + headroom $headroom) beside the checks in${owners}"
    elif mkdir "$s" 2> /dev/null; then lock=$s; break
    else why="for the checks in${owners}"; fi
    [ $merge = 1 ] && [ -z "$(waiting_merge)" ] && echo "$owner $ROOT $mode" > "$mwait"
    if [ $told = 0 ] || [ $((SECONDS - told)) -ge ${STABBY_SLOT_TELL:-300} ]; then
      say "lock: $([ $told = 0 ] || echo "still ")waiting $why${holders:+ (held by $holders)}$([ $told = 0 ] || echo ", $(( (SECONDS - t_wait) / 60 )) min so far")"
      [ $told = 0 ] && slog wait - "$ROOT" "$mode" $owner "$why${holders:+ (held by $holders)}"; told=$SECONDS
    fi
    [ $((SECONDS - t_wait)) -ge ${STABBY_SLOT_GIVE_UP:-5400} ] && { say "lock: gave up after $(( (SECONDS - t_wait) / 60 )) min"; slog giveup - "$ROOT" "$mode" $owner "$why"; rm_mwait; return 1; }
    sleep ${STABBY_SLOT_POLL:-5}
  done
  rm_mwait
  [ "$reduced" = 1 ] && kind="$kind-reduced"
  echo "$kind" > "$lock/kind"; [ -n "$need" ] && echo "$need" > "$lock/need"; echo "$owner $(date +%s) $ROOT $mode" > "$lock/owner"; record > /dev/null 2>&1 & recorder=$!
  t_take=$SECONDS; slog take "${lock##*/}" "$ROOT" "$mode" $owner "waited $((SECONDS - t_wait)) s"
  [ $told != 0 ] && say "lock: waited $((SECONDS - t_wait)) s"
  return 0
}
free_slot() {
  kill $recorder 2> /dev/null; [ -n "$lock" ] || return 0
  local p=""; read -r p _ 2> /dev/null < "$lock/owner"
  [ "$p" = $owner ] && { reap "$lock" "$ROOT"; rm -rf "$lock"; slog free "${lock##*/}" "$ROOT" "$mode" $owner "held $((SECONDS - t_take)) s"; }
  return 0
}
