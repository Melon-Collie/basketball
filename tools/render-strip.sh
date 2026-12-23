#!/usr/bin/env bash
# Renders the figure in motion as sheets of frames: godot/.preview/strips/<name>.png
#   tools/render-strip.sh              every scenario
#   tools/render-strip.sh run layup    just these
#   tools/render-strip.sh --tile=400   bigger frames
# Needs the .NET build of Godot as $GODOT_BIN or `godot` on the path, and the game built (dotnet build godot/game).
set -euo pipefail
cd "$(dirname "$0")/../godot"
godot="${GODOT_BIN:-godot}"
dotnet build game/Basketball.csproj -v q --nologo >/dev/null
run=("$godot" --path game --rendering-driver opengl3 --audio-driver Dummy res://Tools/strip.tscn -- "$@")
if [ -z "${DISPLAY:-}" ]; then LIBGL_ALWAYS_SOFTWARE=1 xvfb-run -a -s "-screen 0 1280x720x24" "${run[@]}"; else "${run[@]}"; fi 2>&1 | grep -E "^wrote|no such|Exception|ERROR.*cs" || true
