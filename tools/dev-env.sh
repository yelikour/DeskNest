# shellcheck shell=bash
# Developer environment for DeskNest on Windows (Git Bash).
#
#   source tools/dev-env.sh
#
# Points Godot at the .NET 10 SDK and locates the Godot 4.8 (.NET) build. Nothing here
# changes machine-wide settings: PATH and DOTNET_ROOT only apply to the current shell.
#
# Override the lookup by setting DESKNEST_GODOT (path to Godot_v*_mono_win64_console.exe)
# and/or DESKNEST_DOTNET (directory containing dotnet.exe).

_dn_to_unix() { if command -v cygpath >/dev/null 2>&1; then cygpath -u "$1"; else echo "$1"; fi; }
_dn_to_win() { if command -v cygpath >/dev/null 2>&1; then cygpath -w "$1"; else echo "$1"; fi; }

if [ -z "$DESKNEST_DOTNET" ]; then
  _dn_user="$(_dn_to_unix "${LOCALAPPDATA:-}")/Microsoft/dotnet"
  if [ -x "$_dn_user/dotnet.exe" ]; then
    DESKNEST_DOTNET="$_dn_user"
  elif [ -x "/c/Program Files/dotnet/dotnet.exe" ] && "/c/Program Files/dotnet/dotnet.exe" --list-sdks 2>/dev/null | grep -q '^10\.'; then
    DESKNEST_DOTNET="/c/Program Files/dotnet"
  fi
fi
unset _dn_user

if [ -n "$DESKNEST_DOTNET" ]; then
  DESKNEST_DOTNET="$(_dn_to_unix "$DESKNEST_DOTNET")"
  export DESKNEST_DOTNET
  export DOTNET_ROOT="$(_dn_to_win "$DESKNEST_DOTNET")"
  export PATH="$DESKNEST_DOTNET:$PATH"
fi

if [ -z "$DESKNEST_GODOT" ]; then
  for _dn_candidate in \
    "$(_dn_to_unix "${LOCALAPPDATA:-}")"/Programs/Godot/*/Godot_v*_mono_win64/Godot_v*_mono_win64_console.exe \
    "/c/Program Files"/Godot/*/Godot_v*_mono_win64/Godot_v*_mono_win64_console.exe \
    "/c/Program Files"/Godot_v*_mono_win64/Godot_v*_mono_win64_console.exe; do
    if [ -f "$_dn_candidate" ]; then DESKNEST_GODOT="$_dn_candidate"; break; fi
  done
fi
unset _dn_candidate
[ -n "$DESKNEST_GODOT" ] && export DESKNEST_GODOT

unset -f _dn_to_unix _dn_to_win
