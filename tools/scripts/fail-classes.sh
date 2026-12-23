#!/usr/bin/env bash
# Classifies each failure of a check run. Usage: fail-classes.sh <check-dir> "<failed steps>" [--csv]
# Classes: fixture (PreconditionUnmet in the TRX, or a Want with no seed in pins.log), invariant (sweep violations, or a
# failed test whose failing source line asserts WorldChecks output), behaviour (an xunit assertion failed with no unmet
# precondition), infra (lock, killed, hang, runaway, aborted test host, OOM/IO/timeout exception types, file-locked build),
# unclassified (anything else, with its exception type). Reads tests.trx, test.log, sweep*.log, pins.log, build.log, and
# the hang and cut files slot-lock.sh writes with the memory and process snapshot at the moment it stopped the check.
# Prints a "failures:" line and one line per failure; --csv prints class=count pairs for stabby-checks.csv.
dir=$1; why=" $2 "; mode=$3
infra_types='System\.(OutOfMemoryException|InsufficientMemoryException|IO\.[A-Za-z]*Exception|UnauthorizedAccessException|TimeoutException|OperationCanceledException|Threading\.Tasks\.TaskCanceledException)'
lines=()
add() { lines+=("$1	$2	$3"); }
cause() { [ -s "$dir/$1" ] && head -1 "$dir/$1" | tr -d '\r\t' | cut -c1-300; }
for s in lock killed hang runaway; do [[ "$why" == *" $s "* ]] || continue
  d=""; case $s in hang|runaway) d=$(cause hang) ;; killed) d=$(cause cut) ;; esac; add infra "$s" "${d:-check step $s}"; done
if [[ "$why" == *" build "* ]]; then
  if grep -q -s -E "MSB302[17]|being used by another process|paging file is too small" "$dir/build.log"; then add infra build "$(grep -m1 -o -E "MSB302[17]|being used by another process|paging file is too small" "$dir/build.log")"
  else steps="${steps:+$steps, }build"; fi
fi
for s in lint eol unity probe; do [[ "$why" == *" $s "* ]] && steps="${steps:+$steps, }$s"; done
if [[ "$why" == *" pins "* ]]; then
  n=0
  while IFS= read -r l; do add fixture pins "${l#pins: }"; n=$((n + 1)); done < <(grep -s "^pins: no seed 1-" "$dir/pins.log")
  [ $n = 0 ] && add unclassified pins "$(head -1 "$dir/pins.sum" 2> /dev/null)"
fi
for z in 256 512; do
  [[ "$why" == *" sweep$z "* ]] || continue
  f="$dir/sweep$z.log"; sum=$(grep -s -E "seeds at" "$f" | tail -1)
  if [ -n "$sum" ]; then
    v=$(sed -n -E 's/.*, ([0-9]+) violations.*/\1/p' <<< "$sum")
    if [ "${v:-0}" -gt 0 ]; then
      k=0
      while IFS= read -r l; do add invariant "sweep$z" "${l#  }"; k=$((k + 1)); done < <(grep -E "^  seed [0-9]+ size [0-9]+:" "$f")
      for ((i = k; i < v; i++)); do add invariant "sweep$z" "violation beyond the printed 30"; done
    else add unclassified "sweep$z" "exit nonzero with 0 violations: $(tail -1 "$f" | tr -d '\r')"; fi
  else
    t=$(grep -s -m1 -o -E "Unhandled exception\. [A-Za-z.]+" "$f" | sed 's/Unhandled exception\. //')
    if [ -n "$t" ] && grep -q -E "^$infra_types$" <<< "$t"; then add infra "sweep$z" "$t"
    elif [ -n "$t" ]; then add unclassified "sweep$z" "$t: $(grep -m1 "Unhandled exception" "$f" | cut -c1-160)"
    else add unclassified "sweep$z" "no summary line: $(tail -1 "$f" 2> /dev/null | tr -d '\r' | cut -c1-160)"; fi
  fi
done
if [[ "$why" == *" tests "* ]]; then
  n=0
  if [ -s "$dir/tests.trx" ]; then
    while IFS=$'\t' read -r name msg file line; do
      n=$((n + 1)); short=${name##*.Tests.}; type=$(grep -o -E "^[A-Za-z_][A-Za-z0-9_.]* :" <<< "$msg" | sed 's/ :$//')
      src=""; [ -n "$file" ] && [ -f "$file" ] && src=$(sed -n "${line}p" "$file")
      prev=""; [ -n "$src" ] && [ "$line" -gt 3 ] && prev=$(sed -n "$((line - 3)),$((line - 1))p" "$file")
      var=$(sed -n -E 's/^\s*Assert\.Empty\(([A-Za-z_][A-Za-z0-9_]*)\);.*/\1/p' <<< "$src")
      if [[ "$type" == *PreconditionUnmet ]] || [[ "$msg" == "PRECONDITION UNMET:"* ]]; then add fixture "$short" "$msg"
      elif [ -n "$type" ] && grep -q -E "^$infra_types$" <<< "$type"; then add infra "$short" "$msg"
      elif [ -n "$type" ]; then add unclassified "$short" "$msg"
      elif grep -q -E "Assert\.(Empty|Null|Equal\(\"\",).*WorldChecks\." <<< "$src" || { [ -n "$var" ] && grep -q -E "WorldChecks\.[A-Za-z]+\(.*\b$var\b" <<< "$prev"; }; then add invariant "$short" "$msg"
      else add behaviour "$short" "$msg"; fi
    done < <(awk '
      function un(s) { gsub(/&lt;/, "<", s); gsub(/&gt;/, ">", s); gsub(/&quot;/, "\"", s); gsub(/&apos;/, "\x27", s); gsub(/&#xD;|\r/, "", s); gsub(/&#xA;/, " ", s); gsub(/&amp;/, "\\&", s); return s }
      /<UnitTestResult / { name = ""; failed = 0; if (match($0, /testName="[^"]*"/)) name = substr($0, RSTART + 10, RLENGTH - 11); failed = ($0 ~ /outcome="Failed"/); msg = ""; inm = 0; ins = 0; file = ""; ln = "" }
      failed && /<Message>/ { inm = 1; t = $0; sub(/.*<Message>/, "", t); if (t ~ /<\/Message>/) { sub(/<\/Message>.*/, "", t); inm = 0 } msg = un(t) }
      failed && inm && !/<Message>/ { t = $0; if (t ~ /<\/Message>/) { sub(/<\/Message>.*/, "", t); inm = 0 } if (length(msg) < 300) msg = msg " " un(t) }
      failed && /<StackTrace>/ { ins = 1 }
      failed && ins && file == "" && match($0, / in [A-Za-z]:[^<]*\.cs:line [0-9]+/) { t = substr($0, RSTART + 4, RLENGTH - 4); file = t; sub(/:line [0-9]+$/, "", file); ln = t; sub(/.*:line /, "", ln) }
      failed && /<\/StackTrace>/ { ins = 0 }
      failed && /<\/UnitTestResult>/ { gsub(/\t/, " ", msg); gsub(/\\/, "/", file); print name "\t" substr(msg, 1, 300) "\t" file "\t" ln; failed = 0 }
    ' "$dir/tests.trx")
  fi
  d=$(cause cut)
  if grep -q -s -E "Test Run Aborted|The active test run was aborted|Test host process crashed" "$dir/test.log"; then add infra tests "$(grep -m1 -o -E "Test Run Aborted|The active test run was aborted[^.]*|Test host process crashed[^.]*" "$dir/test.log")${d:+; slot cut: $d}"
  elif [ $n = 0 ]; then
    if grep -q -s "^WorldGuard: " "$dir/test.log"; then add unclassified tests "WorldGuard: shared world mutated ($(grep -m1 "^WorldGuard: " "$dir/test.log" | cut -c13-80))"
    elif grep -q -s "STABBY_SLOT is not set" "$dir/test.log"; then add infra tests "test assembly ran without a slot"
    elif [ -s "$dir/cut" ]; then add infra tests "slot cut: $(cause cut)"
    else add unclassified tests "exit nonzero with no failed test in tests.trx"; fi
  fi
fi
declare -A c
for l in "${lines[@]}"; do k=${l%%	*}; c[$k]=$(( ${c[$k]:-0} + 1 )); done
order="fixture behaviour invariant infra unclassified"
if [ "$mode" = --csv ]; then
  out=""; for k in $order; do [ -n "${c[$k]}" ] && out="${out:+$out;}$k=${c[$k]}"; done
  [ -z "$out" ] && [ -n "$steps" ] && out="other:${steps//, /+}"; echo "$out"; exit 0
fi
[ ${#lines[@]} = 0 ] && [ -z "$steps" ] && exit 0
parts=""; for k in $order; do [ -n "${c[$k]}" ] && parts="${parts:+$parts, }${c[$k]} $k"; done
echo "failures: ${#lines[@]}${parts:+ ($parts)}${steps:+; other failed steps: $steps}"
printf '%s\n' "${lines[@]}" | head -12 | awk -F'\t' '{ m = $3; if (length(m) > 180) m = substr(m, 1, 177) "..."; printf "  %s %s: %s\n", $1, $2, m }'
[ ${#lines[@]} -gt 12 ] && echo "  ... $(( ${#lines[@]} - 12 )) more"
exit 0
