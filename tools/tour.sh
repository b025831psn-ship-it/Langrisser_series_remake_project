#!/bin/bash
# Plays scenarios on the screen without a person and takes pictures (pc/Game/Tour.cs):
#   tools/tour.sh OUTPUT "SCENARIOS" ["SEEDS"] [PARALLEL]      e.g. tools/tour.sh ~/tour "$(seq 2 31)" "1 2" 4
# Needs `dotnet build pc/Game`, pc/data, xvfb-run, Python with Pillow; GODOT names the engine's program (4.8 with .NET).
# TOUR_MORE=--strong lets every enemy fall at the first blow: for scenarios that are lost when time runs out;
# with --spare NAME nobody attacks that enemy (리아나 in 44 and 59).
# For each game: OUTPUT/sNN_S/log.txt, the single pictures, and sheets of nine with their labels (sheet*.jpg).
# Afterwards one line for each game; "!" means an exception, a hang or a game without an end.
set -u
here=$(cd "$(dirname "$0")/.." && pwd); out=$1; scenarios=$2; seeds=${3:-1}
export GODOT=${GODOT:-$(ls ~/godot/*/Godot*x86_64 | head -1)} here out
one() {
    d=$out/s$1_$2; rm -rf "$d"; mkdir -p "$d/user"
    XDG_DATA_HOME=$d/user timeout "${LIMIT:-900}" xvfb-run -a -s "-screen 0 960x540x24" "$GODOT" --path "$here/pc/Game" --audio-driver Dummy \
        --resolution 960x540 --fixed-fps 20 --disable-vsync res://tour.tscn -- --plain --scenario "$1" --tour "$2" "$d" ${TOUR_MORE:-} > "$d/log.txt" 2>&1
    echo "exit $?" >> "$d/log.txt"
    rm -rf "$d/user"
    python3 "$here/tools/tour_sheets.py" "$d"
    bad=" "; grep -qE "Exception|STUCK|^ERROR|SCRIPT ERROR|end: (lost|given up|stuck)|not shown: .+" "$d/log.txt" && bad="!"; grep -q "^end:" "$d/log.txt" || bad="!"
    echo "$bad s$1 seed $2: $(grep -m1 '^end:' "$d/log.txt" || echo no end) $(tail -1 "$d/log.txt"), $(grep -cE 'Exception|^ERROR|SCRIPT ERROR' "$d/log.txt") errors"
}
export -f one
for s in $scenarios; do for seed in $seeds; do echo "$s $seed"; done; done | xargs -P "${4:-4}" -L 1 bash -c 'one $0 $1'
