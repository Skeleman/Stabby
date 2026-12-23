#!/usr/bin/env bash
# tidy.sh [--apply] [tree name...]: clean-up after merges. Reports lane worktrees (on a b/* branch or in .claude/worktrees) merged
# into origin/main, merged local b/* branches without a worktree, and folders under .claude/worktrees that are no worktree. --apply removes a merged tree
# that holds no change except the files Unity rewrites on open, then deletes the merged local branches and prunes; never --force,
# never a GitHub branch. A tree that is locked or moved its HEAD within a day counts as in use unless it is named.
# Mark a tree in use with: git worktree lock --reason "lane" <tree>. The last line is the summary. Exits 1 only when a removal
# fails part-way.
apply=""; [ "${1:-}" = "--apply" ] && { apply=1; shift; }
main="$(git worktree list --porcelain | sed -n '1s/^worktree //p')"; here="$(git rev-parse --show-toplevel)"
git -C "$main" fetch -q origin
unity='^ M unity/(Assets/Scenes/Game\.unity|Assets/Settings/[^/]+|ProjectSettings/[^/]+|Assets/UniversalRenderPipelineGlobalSettings\.asset|Assets/Viewer/Settings/URP\.asset)$|^\?\? [^ ]+\.meta$'
trees() { git -C "$main" worktree list --porcelain | awk -v OFS='\t' '
  function out() { if (t != "") print t, h, b == "" ? "-" : b, l + 0; t = h = b = ""; l = 0 }
  /^worktree / { out(); t = substr($0, 10) } /^HEAD / { h = $2 } /^branch / { b = substr($2, 12) } /^locked/ { l = 1 }
  END { out() }'; }
now=$(date +%s); removed=0; merged=0; look=0; used=0; open=0
while IFS=$'\t' read -r t h b l; do
  case "$b" in b/*) ;; *) [ "${t%/*}" = "$main/.claude/worktrees" ] || continue ;; esac
  [ "$t" = "$here" ] && { used=$((used + 1)); continue; }
  named=""; for n in "$@"; do [ "${t##*/}" = "$n" ] && named=1; done
  if git -C "$main" merge-base --is-ancestor "$h" origin/main; then is_merged=1; else is_merged=""; fi
  if [ -z "$named" ]; then
    [ "$l" = 1 ] && { used=$((used + 1)); continue; }
    [ -z "$is_merged" ] && { open=$((open + 1)); continue; }
    moved=$(git -C "$t" reflog -1 --format=%ct HEAD 2> /dev/null)
    [ $((now - ${moved:-0})) -lt 86400 ] && { used=$((used + 1)); continue; }
  elif [ -z "$is_merged" ]; then echo "look: $t is not merged"; look=$((look + 1)); continue
  fi
  st=$(git --no-optional-locks -C "$t" status --porcelain 2> /dev/null) || { echo "look: $t gives no status"; look=$((look + 1)); continue; }
  odd=$(grep -v -E "$unity" <<< "$st" | grep -c .)
  [ "$odd" != 0 ] && { echo "look: $t holds $odd changed files of its own"; look=$((look + 1)); continue; }
  [ -z "$apply" ] && { echo "merged: $t"; merged=$((merged + 1)); continue; }
  [ -n "$(find "$t" -type l -print -quit 2> /dev/null)" ] && { echo "look: $t holds a link"; look=$((look + 1)); continue; }
  while IFS= read -r line; do
    [ -z "$line" ] && continue
    case "$line" in " M "*) git -C "$t" restore -- "${line:3}" ;; "?? "*) rm -f -- "$t/${line:3}" ;; esac
  done <<< "$st"
  [ "$l" = 1 ] && git -C "$main" worktree unlock "$t"
  git -C "$main" -c core.longpaths=true worktree remove "$t" || { echo "tidy: removing $t failed part-way"; exit 1; }
  removed=$((removed + 1)); echo "removed: $t"
done < <(trees)
[ -n "$apply" ] && git -C "$main" worktree prune
held=$(trees | cut -f3); branches=0
for b in $(git -C "$main" for-each-ref --format='%(refname:short)' --merged origin/main refs/heads/b/); do
  grep -qxF "$b" <<< "$held" && continue
  [ -n "$apply" ] && git -C "$main" branch -q -d "$b" 2> /dev/null && continue
  branches=$((branches + 1))
done
known=$(trees | cut -f1); stray=0
for d in "$main"/.claude/worktrees/*/; do
  [ -d "$d" ] || continue
  grep -qxF "${d%/}" <<< "$known" || { echo "look: ${d%/} is no worktree"; stray=$((stray + 1)); }
done
echo "tidy: $removed removed, $merged merged trees left, $((look + stray)) to look at, $used in use, $open not merged; $branches merged branches without a tree; $(df -k "$main" | awk 'END { printf "%.0f", $4 / 1048576 }') GB free"
