procs() {
  STABBY_ROOT="$(cygpath -w "$2")" STABBY_ARG="$3" powershell -NoProfile -NonInteractive -EncodedCommand "$(printf '%s' "$1" | iconv -f UTF-8 -t UTF-16LE | base64 -w0)" 2> /dev/null | tr -d '\r'
}
ps_ours='function Ours($p, $re) { $p -and $p.Name -match $re -and $p.CommandLine -and $p.CommandLine.Replace("/", "\").ToLower().Contains($env:STABBY_ROOT.ToLower() + "\") }
$re = "^(Stabby\.Cli|testhost|dotnet|Unity)\.exe$"'
ps_reap="$ps_ours"'
foreach ($l in Get-Content $env:STABBY_ARG) { $id, $name = $l -split " "
  $p = Get-CimInstance Win32_Process -Filter ("ProcessId=" + $id)
  if ((Ours $p $re) -and $p.Name -eq $name) { Stop-Process -Id $id -Force; $name + " " + $id } }'
ps_walk='
$a = @(); $at = @{}; $kids = @{}; $msys = @{}
foreach ($w in $env:STABBY_ARG -split " ") { if ($w -match "^(\d+):(\d+)$") { $msys[[int]$matches[1]] = @($msys[[int]$matches[1]] | Where-Object { $_ }) + [int]$matches[2] } elseif ($w) { $a += [int]$w } }
foreach ($p in Get-CimInstance Win32_Process -Property ProcessId,ParentProcessId,Name,CommandLine,KernelModeTime,UserModeTime,WorkingSetSize,PrivatePageCount,CreationDate,Priority) {
  $at[[int]$p.ProcessId] = $p; $kids[[int]$p.ParentProcessId] = @($kids[[int]$p.ParentProcessId]) + $p }
function Walk($todo, $seen) { while ($todo.Count) { $next = @(); foreach ($i in $todo) { if (-not $seen[$i]) { $seen[$i] = 1; $p = $at[$i]; $p; foreach ($k in $msys[$i]) { $next += $k }
  foreach ($k in $kids[$i]) { if ($p -and $k -and $k.CreationDate -ge $p.CreationDate) { $next += [int]$k.ProcessId } } } }; $todo = $next } }'
ps_record="$ps_ours$ps_walk"'
$cpu = [long]0; $mem = [long]0; $priv = [long]0
foreach ($p in Walk @($a | Select-Object -Skip 2) @{ $a[1] = 1 } | Where-Object { $_ }) {
  $cpu += [long](($p.KernelModeTime + $p.UserModeTime) / 10000); $mem += [long]$p.WorkingSetSize; $priv += [long]$p.PrivatePageCount
  if ($a[0] -and $p.Priority -eq 8) { try { (Get-Process -Id $p.ProcessId -ErrorAction Stop).PriorityClass = "BelowNormal" } catch { } }
  if (Ours $p $re) { [string]$p.ProcessId + " " + $p.Name } }
"cpu " + $cpu; "mem " + $mem; "priv " + $priv'
# Build servers stay, other jobs may be using them; so does tee, which ends with its writers
ps_tree="$ps_walk"'
$stay = @{}; foreach ($p in $at.Values) { if ($p.Name -match "^(tee|conhost|VBCSCompiler|Unity\.Licensing\.Client)\.exe$" -or ($p.Name -eq "dotnet.exe" -and $p.CommandLine -match "VBCSCompiler|/nodemode:")) { $stay[[int]$p.ProcessId] = 1 } }
foreach ($p in Walk $a $stay | Where-Object { $_ }) { [string]$p.ProcessId + " " + $p.CreationDate.Ticks + " " + $p.Name }'
ps_stop='$left = @(foreach ($l in $env:STABBY_ARG -split "\n") { $id, $at, $name = $l -split " ", 3
  try { $p = Get-Process -Id $id -ErrorAction Stop; [void]$p.Handle; if ([math]::Abs($p.StartTime.Ticks - [long]$at) -lt 10) { $p } } catch { } })
$end = (Get-Date).AddSeconds(5)
while (($left = @($left | Where-Object { -not $_.HasExited })).Count -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 200 }
foreach ($p in $left) { try { $p.Kill(); $p.ProcessName + " " + $p.Id } catch { } }'
slog() { printf '%(%F %T)T %s\n' -1 "$*" >> "$common/stabby-slot.log"; }
reap() {
  [ -s "$1/pids" ] || return 0
  local gone; gone=$(procs "$ps_reap" "$2" "$(cygpath -w "$1/pids")" | paste -sd, - | sed 's/,/, /g')
  [ -n "$gone" ] && say "lock: stopped processes of the stalled or dead check in $2: $gone"
  return 0
}
kin() { # kin <pid>: its Windows id, then the parent:child Windows ids of every MSYS process
  # An exec leaves its Windows parent dead, so a script's children are found by their MSYS parents
  local d i p w out; local -A up win
  for d in /proc/[0-9]*; do i=${d##*/}; { read -r p < "$d/ppid" && read -r w < "$d/winpid"; } 2> /dev/null && { up[$i]=$p; win[$i]=$w; }; done
  out=${win[$1]}; for i in "${!up[@]}"; do w=${win[${up[$i]}]}; [ -n "$w" ] && out+=" $w:${win[$i]}"; done; echo "$out"
}
stop_tree() { # stop_tree <pid>: scripts get TERM so their exit traps run, what is left after 5 s is stopped by id
  local d w p list gone; [ "$(cat "/proc/$1/ppid" 2> /dev/null)" = $owner ] || return 1
  list=$(procs "$ps_tree" "$ROOT" "$(kin "$1")")
  for d in /proc/[0-9]*; do w=""; p=""; { read -r w < "$d/winpid"; read -r p < "$d/exename"; } 2> /dev/null; [[ "$p" == /usr/* && $'\n'$list == *$'\n'"$w "* ]] && kill ${d##*/} 2> /dev/null; done
  gone=$(procs "$ps_stop" "$ROOT" "$list" | paste -sd, - | sed 's/,/, /g')
  [ -n "$gone" ] && say "slot: stopped what the job left running: $gone"
  return 0
}
record() {
  local me=$BASHPID rec pp op sl="" out c m v pk=0 vk=0 ref=-1 prog last=-1 sum=0 calm=1 t=$SECONDS nap thrash=$(( ${STABBY_TEST_HEAP_GB:-24} * 966367641 )); rec=$(cat /proc/$me/winpid); prog=$(date +%s)
  [[ $merge = 1 || $mode = alone ]] && calm=0
  trap 'gate_off; kill $sl 2> /dev/null; exit 0' TERM
  while [ -d "$lock" ] && read -r pp < /proc/$me/ppid && [ "$pp" = $owner ] && read -r op _ < "$lock/owner" && [ "$op" = $owner ]; do
    out=$(procs "$ps_record" "$ROOT" "$calm $rec $(kin $owner)"); c=$(sed -n 's/^cpu //p' <<< "$out"); m=$(sed -n 's/^mem //p' <<< "$out"); v=$(sed -n 's/^priv //p' <<< "$out")
    [ -n "$v" ] && { echo "$v" > "$lock/priv"; [ "$v" -gt $vk ] && vk=$v && echo $vk > "$lock/cpeak"; }
    [ -n "$m" ] && { echo "$m" > "$lock/mem"; [ "$m" -gt $pk ] && pk=$m && echo $pk > "$lock/peak"; }
    [ -n "$c" ] && { [ $last -ge 0 ] && [ "$c" -gt $last ] && sum=$((sum + c - last)); last=$c; echo $sum $((SECONDS - t)) > "$lock/cpu"; }
    [ -n "$v" ] && [ "$v" -ge $thrash ] && c=$ref
    if [ -z "$c" ] || [ $ref -lt 0 ] || [ $((c - ref)) -ge 1000 ] || [ $((ref - c)) -ge 1000 ]; then ref=${c:-$ref}; prog=$(date +%s); fi
    echo "$(date +%s) ${c:-0} $prog" > "$lock/beat.new" && mv -f "$lock/beat.new" "$lock/beat" 2> /dev/null
    grep -v -E '^(cpu|mem|priv) ' <<< "$out" | cat - "$lock/pids" 2> /dev/null | grep . | sort -u > "$lock/pids.new" && mv "$lock/pids.new" "$lock/pids" 2> /dev/null
    cover; nap=$((2 + (SECONDS - t) / 4)); sleep $((nap > 15 ? 15 : nap)) & sl=$!; wait $sl
  done
}
memory_cap() { # bytes this job may hold and why: 1.5 times its record and past the reserve the queue keeps free, without a record the room it was let in on
  local q=$need; [ -z "$STABBY_JOB_GROWN" ] || q=0
  [ "${known:--}" = - ] && { [ -z "$freegb" ] || [ $((t_take - free_at)) -gt 5 ]; } && freegb=$(free_gb)
  awk -v r="${known:--}" -v f="$freegb" -v g="$grow" -v h="$headroom" -v q="$q" -v m="$minfree" 'BEGIN {
    if (r != "-") { x = r * 1.5 > r + h ? r * 1.5 : r + h; w = sprintf("its record of %.1f GB", r) }
    else { x = f - g - h; if (q + 0 > x) x = q + 0; if (m > x) x = m + 0; w = sprintf("the %.1f GB it was let in on", x) }
    printf "%.0f %s", x * 1073741824, w }'
}
hang_guard() { # hang_guard <hang-file> <logs...>: logs growing is progress; none for STABBY_HANG_SEC fails as hang, memory past memory_cap as runaway, both stopping HANG_CHILD and all it started, and recorded processes. A job whose slot another one freed is stopped too
  local hf=$1 last="" sig idle=$SECONDS own lost=0 cap record p v end; shift; read -r cap record <<< "$(memory_cap)"
  while sleep ${STABBY_HANG_POLL:-5}; do
    own=""; p=0; v=0; read -r own _ 2> /dev/null < "$lock/owner"; read -r p 2> /dev/null < "$lock/peak"; read -r v 2> /dev/null < "$lock/cpeak"; sig=$(stat -c %s "$@" 2> /dev/null)
    if [ "$own" != $owner ]; then lost=$((lost + 1)); [ $lost = 1 ] && continue
      [ -n "$HANG_CHILD" ] && { echo "hang, another job freed its slot" > "$hf"; stop_tree "$HANG_CHILD"; }; return 0; fi
    lost=0; end=""; [ "${v:-0}" -gt "${p:-0}" ] && p=$v
    if [ "${p:-0}" -gt "$cap" ]; then end="runaway, it grew to $(gb "$p") GB against $record"; slog runaway "${lock##*/}" "$ROOT" "$mode" $owner "${end#*, }"
    elif [ "$sig" != "$last" ]; then last=$sig; idle=$SECONDS; touch "$lock/progress"
    elif [ $((SECONDS - idle)) -ge ${STABBY_HANG_SEC:-900} ]; then end="hang, no log output for $((SECONDS - idle)) s"; fi
    if [ -n "$end" ]; then
      { echo "$end; $(snapshot "$lock")"; for f; do [ -s "$f" ] && echo "${f##*/}: $(tail -1 "$f" | tr -d '\r' | cut -c1-200)"; done; } > "$hf"; [ -n "$HANG_CHILD" ] && { stop_tree "$HANG_CHILD" || kill "$HANG_CHILD" 2> /dev/null; }; reap "$lock" "$ROOT"; return 0; fi
  done
}
log_file() { # log_file <command...>: the file a Unity run logs to instead of the console, so a quiet run that still writes there is not taken for hung
  local a was=""; for a; do [ "${was,,}" = -logfile ] && [ "$a" != - ] && echo "$a"; was=$a; done
}
free_gb() {
  [ -n "$STABBY_CHECK_FREE_GB" ] && { echo "$STABBY_CHECK_FREE_GB"; return; }
  local c; c=$(powershell -NoProfile -NonInteractive -Command '(Get-CimInstance Win32_OperatingSystem).FreeVirtualMemory' 2> /dev/null | tr -d '\r')
  awk -v c="$c" '/^MemFree/ { f = $2 } END { printf "%.1f", (c ~ /^[0-9]+$/ && c + 0 < f ? c : f) / 1048576 }' /proc/meminfo
}
ram_gb() { awk '/^MemTotal/ { printf "%.1f", $2 / 1048576 }' /proc/meminfo; }
headroom=$(awk -v r="$(ram_gb)" -v f="${STABBY_SLOT_HEADROOM:-0.1}" 'BEGIN { printf "%.1f", r * f }')
past() { # past <kind> [branch]: highest peak GB, longest run s and mean cores of its last 5 good runs, without any those of its base kind, and its record, the highest of its last 10 good runs or -. With a branch, for a job that grew: half again the most its stopped runs there reached since its last good one, and no record
  [ -n "$1" ] && [ -f "$common/stabby-checks.csv" ] && awk -F, -v k="$1" -v by="$2" '
    function top() { return $10 > $12 + 0 ? $10 + 0 : $12 + 0 }
    function add(t,  i) { i = n[t]++ % 5; p[t, i] = top(); r[t, i] = $6 + 0; c[t, i] = $17 + 0 }
    BEGIN { base = k; sub(/:.*/, "", base) }
    $10 == "" || ($17 == "" && $10 < 0.3 && $6 >= 30) { next }
    by != "" && $2 == by && $9 == k { cut = $7 == 0 ? 0 : top() > cut ? top() : cut }
    $7 != 0 { next }
    $9 == k { add("own"); good[m++ % 10] = top() }
    { b = $9; sub(/:.*/, "", b); if (b == base) add("base") }
    END { t = n["own"] ? "own" : "base"; if (!n[t] && !cut) exit
      for (i = 0; i < 5; i++) { if (p[t, i] > P) P = p[t, i]; if (r[t, i] > R) R = r[t, i]; if (c[t, i] > 0) { C += c[t, i]; q++ } }
      for (i in good) if (good[i] > G) G = good[i]
      print (by == "" ? P + 0 : cut ? cut * 1.5 : "-"), (n[t] ? int(R) : "-"), (q ? int(C / q + 0.95) : "-"), (m && by == "" ? G + 0 : "-") }' "$common/stabby-checks.csv"
}
cores_used() { local u="" s; [ -n "$lock" ] && read -r u s 2> /dev/null < "$lock/cpu"; [ -n "$u" ] && awk -v u="$u" -v s="$s" 'BEGIN { if (s >= 5) printf "%.1f", u / 1000 / s }'; }
peak_gb() { local b=""; [ -n "$lock" ] && read -r b 2> /dev/null < "$lock/${1:-peak}"; [ -n "$b" ] && awk -v b="$b" 'BEGIN { printf "%.1f", b / 1073741824 }'; }
infra_re='Test Run Aborted|OutOfMemoryException|being used by another process|MSB302[17]|paging file is too small|: error (CS|NETSDK|MSB)[0-9]+'
fail_class() { local fail=$1 why=" $2 "; shift 2; [ "$fail" = 0 ] && return 0
  if [[ "$why" == *" lock "* || "$why" == *" killed "* || "$why" == *" hang "* || "$why" == *" runaway "* ]] || grep -q -s -E "$infra_re" "$@"; then echo infra; else echo world-check; fi; }
snapshot() {
  local f v out=""; for f in mem peak cpeak; do v="?"; read -r v 2> /dev/null < "$1/$f"; out+="$f $v "; done
  { echo "$out"; cat "$1/pids" 2> /dev/null; } | awk -v free="$(free_gb)" '
    NR == 1 { for (i = 1; i < NF; i += 2) printf "%s %s GB, ", $i, ($(i + 1) == "?" ? "?" : sprintf("%.1f", $(i + 1) / 1073741824)); next }
    !n[$2]++ { name[++k] = $2 }
    END { printf "free %s GB, procs", free; for (i = 1; i <= k; i++) printf " %s x%s", name[i], n[name[i]]; print "" }'
}
gb() { awk -v b="$1" 'BEGIN { if (b != "") printf "%.1f", b / 1073741824 }'; }
cut_cause() { [ -n "$otree" ] && [ -d "$otree/out/check" ] && echo "$(date +%T) slot ${1##*/} cut by ${ROOT##*/}: $2; $(snapshot "$1")" >> "$otree/out/check/cut"; return 0; }
dead_row() {
  local k="" b="" v="" br r; read -r k 2> /dev/null < "$1/kind"; read -r b 2> /dev/null < "$1/peak"; read -r v 2> /dev/null < "$1/cpeak"; br=$(git -C "$otree" branch --show-current 2> /dev/null)
  cut_cause "$1" "its job is gone"
  tail -n 80 "$common/stabby-checks.csv" 2> /dev/null | awk -F, -v b="$br" -v m="$omode" -v k="$k" -v t="$(date -d "-$beat_max sec" '+%F %T')" -v a="$age" '
    $1 >= t && $2 == b && $3 == m && $9 == k && $8 ~ /killed/ && $6 <= a && $6 + 60 >= a { f = 1 } END { exit !f }' && return 0
  r="$(date '+%F %T'),$br,$omode,0,0,$age,1,killed,$k,$(gb "$b"),infra,$(gb "$v"),,,,,"
  echo "$r" >> "$common/stabby-checks.csv"
  case "$k" in check*|merge*|daily*) [ -d "$otree/out/check" ] && bash "$ROOT/tools/scripts/check-archive.sh" "$otree/out/check" "$r" killed 1;; esac
}
low=("$common/stabby-check.lock" "$common/stabby-check.lock2"); gate="$common/stabby-check.gate"; gated=""; ncores=$(nproc)
gate_on() {
  local p t=$SECONDS
  until mkdir "$gate" 2> /dev/null; do
    p=""; read -r p 2> /dev/null < "$gate/pid"
    if { [ -n "$p" ] && ! kill -0 "$p" 2> /dev/null; } || [ -n "$(find "$gate" -maxdepth 0 -mmin +2 2> /dev/null)" ]; then mv "$gate" "$gate$BASHPID" 2> /dev/null && rm -rf "$gate$BASHPID"; fi
    [ $((SECONDS - t)) -ge 60 ] && return 1
    sleep 0.2
  done
  gated=1; echo $BASHPID > "$gate/pid"
}
gate_off() { [ -n "$gated" ] && rm -rf "$gate"; gated=""; return 0; }
extras() { local s; extra=(); for s in "$common"/stabby-check.lock*; do [[ "$s" =~ \.lock([3-9]|[1-9][0-9]+)$ ]] && [ -d "$s" ] && extra+=("$s"); done; }
covered() { local s t; for s in "${low[@]}"; do t=""; read -r t 2> /dev/null < "$s/for"; [ "$t" = "${1##*/}" ] && { echo "$s"; return 0; }; done; return 1; }
stand_in() {
  rm -f "$1"/{kind,beat,pids,progress,mem,priv,peak,cpeak,cpu,plan}; echo "${2##*/}" > "$1/for"; cp "$2/need" "$1/need" 2> /dev/null
  cp "$2/owner" "$1/owner.new" && mv -f "$1/owner.new" "$1/owner"
}
cover() {
  # A script from before extra slots sees only the first two, so an extra job must hold one of them once it is free
  local s; [[ " ${low[*]} " == *" $lock "* ]] && return 0
  s=$(covered "$lock") && { cp "$lock/mem" "$s/mem" 2> /dev/null; return 0; }
  for s in "${low[@]}"; do [ -d "$s" ] || { gate_on && { [ -d "$lock" ] && mkdir "$s" 2> /dev/null && stand_in "$s" "$lock"; gate_off; }; return 0; }; done
}
release() {
  local s o="" t="$common/stabby-check.drop$BASHPID"
  if [[ " ${low[*]} " == *" $1 "* ]]; then
    extras; for s in "${extra[@]}"; do read -r o _ 2> /dev/null < "$s/owner"; covered "$s" > /dev/null || ! kill -0 "$o" 2> /dev/null || { stand_in "$1" "$s"; return 0; }; done
  fi
  mv "$1" "$t" 2> /dev/null && rm -rf "$t" || rm -rf "$1"
}
beat_max=${STABBY_SLOT_BEAT:-180}; idle_max=${STABBY_SLOT_IDLE:-900}
drop() {
  local o=""; read -r o 2> /dev/null < "$1/owner"; [ "$o" = "$oline" ] || return 0
  slog cut "${1##*/}" "$otree" "$omode" "$opid" "$2"
  [ "$2" = "its job is gone" ] || cut_cause "$1" "$2"
  [ -n "$opid" ] && say "lock: freed ${1##*/} held by ${otree##*/} ($omode, pid $opid, $(( age / 60 )) min): $2"
  release "$1"
}
held() {
  local oline="" opid="" ostart="" otree="" omode="" okind="" omem="" opriv="" twin="" kp="" kr="" kc="" q="" bt="" bc="" bp="" pm now age=0 stall=""
  read -r twin 2> /dev/null < "$1/for"; [ -n "$twin" ] && { [ -d "$common/$twin" ] || release "$1"; return 1; }
  read -r oline 2> /dev/null < "$1/owner"; read -r opid ostart otree omode <<< "$oline"; read -r okind 2> /dev/null < "$1/kind"
  now=$EPOCHSECONDS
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
  owners+=" ${otree:-another-tree}"; holders+="${holders:+, }${otree##*/} (${omode:-?}, pid ${opid:-?}, $(( age / 60 )) min)"; n=$((n + 1))
  read -r omem 2> /dev/null < "$1/mem"; read -r opriv 2> /dev/null < "$1/priv"; read -r kp kr kc 2> /dev/null < "$1/plan"
  if [ -z "$kp" ]; then
    read -r kp kr kc _ <<< "$(past "$okind")"; read -r q 2> /dev/null < "$1/need"
    [ -n "$q" ] && kp=$(awk -v q="$q" -v p="${kp:-$q}" 'BEGIN { print q < p ? q : p }')
  fi
  [ "${kc:--}" = - ] && kc=$(awk -v u="${bc:-0}" -v s="$age" -v c=$ncores 'BEGIN { print (u > 0 && s > 30 ? int(u / 1000 / s + 0.95) : int(c / 4)) }')
  [ "${kr:--}" = - ] && kr=600
  busy=$((busy + kc)); [ $((kr - age)) -gt $rest ] && rest=$((kr - age))
  [ "${kp:--}" = - ] && { nohist=1; kp=0; }
  read -r grow kp <<< "$(awk -v g="$grow" -v p="$kp" -v m="${omem:-0}" -v v="${opriv:-0}" 'BEGIN { u = (m > v ? m : v) / 1073741824; if (u > p) p = u; printf "%.1f %.1f", g + p - u, p }')"
  running+="R $((kr > age ? kr - age : age / 2)) $kc $kp $otree $((kr > age ? 0 : ostart))"$'\n'
  [ "$omode" = alone ] && aheld+=" alone job in $otree"
  return 0
}
mwait="$common/stabby-check.merge-wait"; wait_at="$common/stabby-check.wait"
rm_mwait() { local wpid=""; read -r wpid _ 2> /dev/null < "$mwait"; [ "$wpid" = $owner ] && rm -f "$mwait"; rm -f "$wait_at$owner"; return 0; }
waiting_merge() { # sets wm
  local wpid="" wtree="" wmode=""; wm=""; read -r wpid wtree wmode 2> /dev/null < "$mwait"
  [ "$wmode" = alone ] && [ -f "$wait_at$wpid" ] && return 0
  [ -n "$wpid" ] && [ "$wpid" != $owner ] && kill -0 "$wpid" 2> /dev/null && [ -n "$(find "$mwait" -mmin -2 2> /dev/null)" ] &&
    { [ "$wmode" = alone ] && wm="alone job" || wm="merge check"; wm+=" waiting in $wtree"; }
}
minfree=${STABBY_CHECK_MIN_FREE_GB:-12}; lock=""; why=""
heap_full=${STABBY_TEST_HEAP_GB:-24}; heap_floor=${STABBY_CHECK_HEAP_FLOOR_GB:-8}; heap_rest=${STABBY_CHECK_REST_GB:-2}; heap=$heap_full; reduced=0; need=""
fit_mode() {
  local f=$freegb
  if [ "$mine" = - ] || awk -v f="$f" -v p="$mine" -v g="$grow" -v h="$headroom" 'BEGIN { exit !(f >= p + g + h) }'; then
    heap=$heap_full; reduced=0; need=${mine/#-/}; fullneed=""; return 0
  fi
  fullneed=$(awk -v p="$mine" -v g="$grow" -v h="$headroom" 'BEGIN { printf "%.1f", p + g + h }')
  heap=$(awk -v f="$f" -v g="$grow" -v h="$headroom" -v r="$heap_rest" -v c="$heap_full" 'BEGIN { x = int(f - g - h - r); print (x > c ? c : x) }')
  reduced=1; need=$((heap + heap_rest))
  [ "$heap" -ge "$heap_floor" ] && return 0
  why="for $(awk -v a=$((heap_floor + heap_rest)) -v g="$grow" -v h="$headroom" 'BEGIN { printf "%.1f", a + g + h }') GB free to run reduced (heap floor $heap_floor + rest $heap_rest + running jobs' remaining growth $grow + headroom $headroom; full speed needs $fullneed), $f GB free${owners:+ beside the checks in$owners}"
  return 1
}
scan() {
  local s; owners=""; holders=""; aheld=""; running=""; grow=0; nohist=0; n=0; busy=0; rest=0; spot=""; wm=""
  extras; for s in "${low[@]}" "${extra[@]}"; do [ -d "$s" ] && held "$s"; done
  for s in "${low[@]}"; do [ -d "$s" ] || { spot=$s; break; }; done
  if [ -z "$spot" ] && [ -n "$(cat "${low[@]/%//plan}" "${low[@]/%//for}" 2> /dev/null)" ]; then s=3; while [ -d "$low$s" ]; do s=$((s + 1)); done; spot=$low$s; fi
  [ $merge = 0 ] && waiting_merge
  return 0
}
gone_first() { [ "$mrun" != - ] && [ $mrun -le $rest ]; }
must_wait() {
  local total
  if [[ "$owners " == *" $ROOT "* ]]; then why="for the check in this tree"
  elif [ -n "$aheld" ]; then why="for the$aheld, which runs alone"
  elif [ "$mode" = alone ] && [ -n "$owners" ]; then why="for the checks in${owners} to finish, to run alone"
  elif [ -n "$wm" ] && ! { gone_first && { [[ "$wm" == alone* ]] || awk -v p="$mine" -v r="$heap_rest" 'BEGIN { exit !(p <= r) }'; }; }; then why="for the $wm"
  elif [ $n -ge 2 ] && [ $merge = 0 ] && [ $((busy + mcores)) -gt $ncores ] && ! { [ $((mcores * 10)) -le $ncores ] && gone_first; }; then why="for $mcores of $ncores cores beside the checks in${owners} (they use $busy)"
  elif [ -z "$spot" ]; then why="for the checks in${owners}, whose scripts know two slots"
  elif [ $n -eq 0 ] && [ -z "$scale" ]; then return 1
  elif [ -z "$freegb" ] || [ $((SECONDS - free_at)) -gt 5 ]; then why=measure
  elif { [ $nohist = 1 ] || [ "$mine" = - ]; } && [ $n -ge 1 ]; then
    awk -v f="$freegb" -v m="$minfree" 'BEGIN { exit !(f >= m) }' && return 1
    why="for $minfree GB free to run beside the checks in${owners} (no peak history)"
  elif [ -n "$scale" ]; then ! fit_mode
  else
    total=$(awk -v a="$mine" -v b="$grow" -v h="$headroom" -v f="$freegb" 'BEGIN { t = sprintf("%.1f", a + b + h); print t; exit !(f + 0 >= t + 0) }') && return 1
    why="for $total GB free physical and commit ($kind peak $mine + running jobs' remaining growth $grow + headroom $headroom) beside the checks in${owners}"
  fi
}
older_first() { # sets why when starting now could delay a job that came earlier: by its record this one neither ends before the older one fits nor leaves it room then
  local f at seen line list=""; [ $merge = 1 ] && return 1
  for f in "$wait_at"[0-9]*; do
    read -r at seen line 2> /dev/null < "$f" || continue
    if ! kill -0 "${f#"$wait_at"}" 2> /dev/null || [ $((EPOCHSECONDS - seen)) -gt 120 ]; then rm -f "$f"
    elif [ "$at" -lt $arrive ]; then list+="W $at $line"$'\n'; fi
  done
  [ -n "$list" ] || return 1
  [ -n "$freegb" ] && [ $((SECONDS - free_at)) -le 5 ] || { why=measure; return 0; }
  why=$(sort -k1,1 -k2,2n <<< "$running$list" | awk -v tree="$ROOT" -v mode="$mode" -v need="${need:-$least}" -v run="$mrun" -v cores=$mcores -v all=$ncores -v free="$freegb" -v grow="$grow" -v head="$headroom" '
    $1 == "R" { left[++n] = $2; c[n] = $3; m[n] = $4; at[n] = $5; late[n] = $6 * 1000000; busy += $3; next }
    NF { b = busy; room = free - grow - head; t = 0
      for (k = 0; k <= n; k++) { if (k) { b -= c[k]; room += m[k]; if (late[k] < $2 && left[k] > t) t = left[k] }
        here = 0; for (i = k + 1; i <= n; i++) here += at[i] == $3
        if (!here && ($4 != "alone" || k == n) && (n - k < 2 || b + $7 <= all) && (room >= $5 || k == n && $4 ~ /^(adhoc|alone)$/)) break }
      if (k > n || run != "-" && run + 0 <= t) next
      if (mode != "alone" && $4 != "alone" && $3 != tree && (k == n || b + $7 + cores <= all) && room >= $5 + need) next
      sub(/.*\//, "", $3); print "for its turn behind " $3; exit }')
  [ -n "$why" ]
}
take_slot() {
  local n busy rest spot wm mine mrun mcores least running still extra arrive=${EPOCHREALTIME/[.,]/}; t_wait=$SECONDS; told=0; owner=$BASHPID; freegb=""; free_at=0
  read -r mine mrun mcores known <<< "$(past "$kind" ${STABBY_JOB_GROWN:+"$(git branch --show-current)"})"; mine=${mine:--}; mrun=${mrun:--}; [ "${mcores:--}" = - ] && mcores=$((ncores / (${scale:-0} ? 2 : 4)))
  least=$mine; [ "$mine" != - ] && [ -z "$scale" ] || least=$(awk -v p="$mine" -v m="$minfree" -v h="$headroom" -v f="${scale:+$((heap_floor + heap_rest))}" 'BEGIN { if (p == "-") p = m - h; print (f != "" && f + 0 < p + 0 ? f : p) }')
  compgen -G "$common/stabby-check.lock*" > /dev/null && { freegb=$(free_gb); free_at=$SECONDS; }
  while :; do
    why="for the slot gate"
    if gate_on; then
      [ $merge = 1 ] || echo "$arrive $EPOCHSECONDS $ROOT $mode $least $mrun $mcores" > "$wait_at$owner"
      scan
      if ! must_wait && ! older_first && mkdir "$spot" 2> /dev/null; then lock=$spot; break; fi
      gate_off
      [ "$why" = measure ] && { freegb=$(free_gb); free_at=$SECONDS; continue; }
    fi
    [[ $merge = 1 || $mode = alone ]] && { waiting_merge; [ -z "$wm" ] && echo "$owner $ROOT $mode" > "$mwait"; }
    if [ $told = 0 ] || [ $((SECONDS - told)) -ge ${STABBY_SLOT_TELL:-300} ]; then
      still=""; [ $told = 0 ] || still=", $(( (SECONDS - t_wait) / 60 )) min so far"
      say "lock: ${still:+still }waiting $why${holders:+ (held by $holders)}$still"
      [ $told = 0 ] && slog wait - "$ROOT" "$mode" $owner "$why${holders:+ (held by $holders)}"; told=$SECONDS
    fi
    [ $((SECONDS - t_wait)) -ge ${STABBY_SLOT_GIVE_UP:-5400} ] && { say "lock: gave up after $(( (SECONDS - t_wait) / 60 )) min"; slog giveup - "$ROOT" "$mode" $owner "$why"; rm_mwait; return 1; }
    sleep ${STABBY_SLOT_POLL:-5}
  done
  rm_mwait
  [ "$reduced" = 1 ] && kind="$kind-reduced"
  [ -n "$need" ] || need=${mine/#-/}
  echo "$kind" > "$lock/kind"; [ -n "$need" ] && echo "$need" > "$lock/need"; echo "${need:--} $mrun $mcores" > "$lock/plan"; echo "$owner $EPOCHSECONDS $ROOT $mode" > "$lock/owner"; gate_off; record > /dev/null 2>&1 & recorder=$!
  t_take=$SECONDS; slog take "${lock##*/}" "$ROOT" "$mode" $owner "waited $((SECONDS - t_wait)) s"
  [ $told != 0 ] && say "lock: waited $((SECONDS - t_wait)) s"
  return 0
}
free_slot() {
  kill $recorder 2> /dev/null; gate_off; [ -n "$lock" ] || return 0
  local p="" s; read -r p _ 2> /dev/null < "$lock/owner"
  if [ "$p" = $owner ]; then
    reap "$lock" "$ROOT"; gate_on; s=$(covered "$lock"); release "$lock"; [ -n "$s" ] && release "$s"; gate_off
    slog free "${lock##*/}" "$ROOT" "$mode" $owner "held $((SECONDS - t_take)) s"
  fi
  return 0
}
