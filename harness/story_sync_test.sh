#!/bin/sh
# Story progress made by a CLIENT reaches the host (loopback). A hosts <level>; B joins early, then B uses
# objects whose scripts both react to "use" and save state, including player-bound ones that interaction
# replay does not share. Afterwards both dump everything their save would write; story keys must match.
# usage: sh story_sync_test.sh [level] [outdir] [extra args for both, e.g. -coopNoStory]
L=${1:-Russian_Consolate_D_01}
H=$(cd "$(dirname "$0")" && pwd); OUT=$H/${2:-out-story}; EXTRA=$3
A=$(cd "$H/../test-install/windows" && pwd); B=$(cd "$H/../test-install-b/windows" && pwd)
WIN="-screen-fullscreen 0 -screen-width 800 -screen-height 450"
mkdir -p "$OUT"; rm -f "$OUT"/*.txt "$OUT"/*.log
taskkill //F //IM jazzpunk.exe >/dev/null 2>&1
cd "$A" && rm -f BepInEx/LogOutput.log
./jazzpunk.exe $WIN -coopHost 27960 -coopBind 127.0.0.1 -coopName Alice -probeLevel "$L" $EXTRA \
  -botReport "$OUT/A.txt" -botQuitAfter 140 >/dev/null 2>&1 &
sleep 8
. "$H/launch_b.sh" "$B" "$OUT" $WIN -coopJoin 127.0.0.1:27960 -coopName Bob $EXTRA \
  -botStory 15 10 -botSaveCmpAt 70 -botReport "$OUT/B.txt" -botQuitAfter 90
i=0; while [ $i -lt 240 ]; do sleep 3; i=$((i+3)); tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' || break; done
tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' && { echo "TIMEOUT"; taskkill //F //IM jazzpunk.exe >/dev/null 2>&1; }
sleep 1
cp "$A/BepInEx/LogOutput.log" "$OUT/A.log"; cp "$B/BepInEx/LogOutput.log" "$OUT/B.log"
python -I "$H/check_story_sync.py" "$OUT"
