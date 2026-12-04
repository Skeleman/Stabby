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
$all = Get-CimInstance Win32_Process -Property ProcessId,ParentProcessId,Name,CommandLine; $todo = @([int]$env:STABBY_ARG); $seen = @{}
while ($todo.Count) { $next = @(); foreach ($p in $all) { if ($todo -contains $p.ParentProcessId -and -not $seen[$p.ProcessId]) {
  $seen[$p.ProcessId] = 1; $next += $p.ProcessId; if (Ours $p $re) { [string]$p.ProcessId + " " + $p.Name } } }; $todo = $next }'
reap() {
  [ -s "$1/pids" ] || return 0
  local gone; gone=$(procs "$ps_reap" "$2" "$(cygpath -w "$1/pids")" | paste -sd, - | sed 's/,/, /g')
  [ -n "$gone" ] && say "lock: stopped orphans of the dead check in $2: $gone"
  return 0
}
record() {
  local me sl=""; me=$(cat /proc/$$/winpid); trap 'kill $sl 2> /dev/null; exit 0' TERM
  while [ -d "$lock" ] && kill -0 $$ 2> /dev/null; do
    procs "$ps_record" "$ROOT" "$me" | cat - "$lock/pids" 2> /dev/null | grep . | sort -u > "$lock/pids.new" && mv "$lock/pids.new" "$lock/pids" 2> /dev/null
    sleep 15 & sl=$!; wait $sl
  done
}
free_gb() { awk '/^MemFree/ { f = int($2 / 1048576) } END { print f + 0 }' /proc/meminfo; }
held() {
  local opid="" ostart="" otree="" omode=""; read -r opid ostart otree omode < "$1/owner" 2> /dev/null
  [ -z "$ostart" ] && [ -n "$(find "$1" -maxdepth 0 -mmin +2 2> /dev/null)" ] && { rm -rf "$1"; return 1; }
  if [ -n "$ostart" ] && ! kill -0 "$opid" 2> /dev/null; then reap "$1" "$otree"; rm -rf "$1"; return 1; fi
  if [ -n "$ostart" ] && [ $(( $(date +%s) - ostart )) -gt 7200 ]; then rm -rf "$1"; return 1; fi
  owners+=" ${otree:-another-tree}"
  case "$omode" in merge) mheld+=" merge check in $otree" ;; alone) mheld+=" alone job in $otree" ;; esac
}
mwait="$common/stabby-check.merge-wait"
rm_mwait() { local wpid=""; read -r wpid _ 2> /dev/null < "$mwait"; [ "$wpid" = $$ ] && rm -f "$mwait"; return 0; }
waiting_merge() {
  local wpid="" wtree="" wmode=""; read -r wpid wtree wmode 2> /dev/null < "$mwait"
  [ -n "$wpid" ] && [ "$wpid" != $$ ] && kill -0 "$wpid" 2> /dev/null && echo "$([ "$wmode" = alone ] && echo "alone job" || echo "merge check") waiting in $wtree"
}
slots=("$common/stabby-check.lock" "$common/stabby-check.lock2"); minfree=${STABBY_CHECK_MIN_FREE_GB:-12}; lock=""; why=""
take_slot() {
  t_wait=$SECONDS; told=0
  while :; do
    owners=""; mheld=""; wm=""; [ $merge = 0 ] && wm=$(waiting_merge)
    for s in "${slots[@]}"; do [ -d "$s" ] && held "$s"; done
    if [[ "$owners " == *" $ROOT "* ]]; then why="for the check in this tree"
    elif [ -n "$mheld" ]; then why="for the$mheld, which runs alone"
    elif [ $merge = 1 ] && [ -n "$owners" ]; then why="for the checks in${owners} to finish, to run alone"
    elif [ -n "$wm" ]; then why="for the $wm"
    elif mkdir "${slots[0]}" 2> /dev/null; then lock=${slots[0]}; break
    elif [ "$(free_gb)" -lt "$minfree" ]; then why="for $minfree GB free to run beside the check in${owners}"
    elif mkdir "${slots[1]}" 2> /dev/null; then lock=${slots[1]}; break
    else why="for the checks in${owners}"; fi
    [ $merge = 1 ] && [ -z "$(waiting_merge)" ] && echo "$$ $ROOT $mode" > "$mwait"
    [ $told = 0 ] && { say "lock: waiting $why"; told=1; }
    [ $((SECONDS - t_wait)) -ge ${STABBY_SLOT_GIVE_UP:-5400} ] && { say "lock: gave up after $(( (SECONDS - t_wait) / 60 )) min"; rm_mwait; return 1; }
    sleep ${STABBY_SLOT_POLL:-5}
  done
  rm_mwait
  echo "$$ $(date +%s) $ROOT $mode" > "$lock/owner"; record > /dev/null 2>&1 & recorder=$!
  [ $told = 1 ] && say "lock: waited $((SECONDS - t_wait)) s"
  return 0
}
