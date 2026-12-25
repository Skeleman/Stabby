# Sourced by the other scripts. Override UNITY_EXE or DOTNET_HOME in the environment.
case "$0 ${1:-}" in *.sh\ --help|*.sh\ -h) sed -n '2,${/^#/!q;s/^# \{0,1\}//p}' "$0"; exit 0 ;; esac
UNITY_EXE="${UNITY_EXE:-/c/Unity/6000.5.8f1/Editor/Unity.exe}"
if [ -z "$DOTNET_HOME" ] && [ -n "$LOCALAPPDATA" ] && [ -x "$(cygpath -u "$LOCALAPPDATA")/Microsoft/dotnet/dotnet.exe" ]; then DOTNET_HOME="$(cygpath -u "$LOCALAPPDATA")/Microsoft/dotnet"; fi
if [ -n "$DOTNET_HOME" ]; then export PATH="$DOTNET_HOME:$PATH" DOTNET_ROOT="$DOTNET_HOME"; fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
ROOT="$(git rev-parse --show-toplevel)"
main_root="$(git rev-parse --path-format=absolute --git-common-dir 2> /dev/null)"; main_root="${main_root%/.git}"
if [ -n "$ROOT" ] && [ -d "$main_root/src" ] && [ "$main_root" != "$ROOT" ]; then
  # Burst hashes source paths, so lane trees compile Burst code under main's paths to reuse main's BurstCache
  rsp="-pathmap:$(cygpath -w "$ROOT")=$(cygpath -w "$main_root")"
  for d in "$ROOT"/src/Stabby.World "$ROOT"/src/Stabby.Content "$ROOT"/unity/Assets/Game "$ROOT"/unity/Assets/Viewer; do
    if [ -d "$d" ] && [ "$(cat "$d/csc.rsp" 2> /dev/null)" != "$rsp" ]; then echo "$rsp" > "$d/csc.rsp"; fi
  done
fi
unset main_root rsp d
