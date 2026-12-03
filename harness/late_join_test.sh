#!/bin/sh
# Story sync on late join (loopback). A hosts <level> and uses saveable objects (story state changes on A only);
# B joins ~75 s later, receives A's save snapshot, loads it; both then dump everything their save would write.
# usage: sh late_join_test.sh [level] [outdir] [extra args for B, e.g. -coopNoSnapshot]
L=${1:-Russian_Consolate_D_01}
H=$(cd "$(dirname "$0")" && pwd); OUT=$H/${2:-out-late}; BEXTRA=$3
A=$(cd "$H/../test-install/windows" && pwd); B=$(cd "$H/../test-install-b/windows" && pwd)
WIN="-screen-fullscreen 0 -screen-width 800 -screen-height 450"
mkdir -p "$OUT"; rm -f "$OUT"/*.txt "$OUT"/*.log
taskkill //F //IM jazzpunk.exe >/dev/null 2>&1
cd "$A" && rm -f BepInEx/LogOutput.log
./jazzpunk.exe $WIN -coopHost 27960 -coopBind 127.0.0.1 -coopName Alice -probeLevel "$L" \
  -botStory 15 10 -botReport "$OUT/A.txt" -botQuitAfter 170 >/dev/null 2>&1 &
sleep 75
cd "$B" && rm -f BepInEx/LogOutput.log jazzpunk_Data/output_log.txt
./jazzpunk.exe $WIN -coopJoin 127.0.0.1:27960 -coopName Bob $BEXTRA \
  -botSaveCmp 6 -botReport "$OUT/B.txt" -botQuitAfter 40 >/dev/null 2>&1 &
i=0; while [ $i -lt 260 ]; do sleep 3; i=$((i+3)); tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' || break; done
tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' && { echo "TIMEOUT"; taskkill //F //IM jazzpunk.exe >/dev/null 2>&1; }
sleep 1
cp "$A/BepInEx/LogOutput.log" "$OUT/A.log"; cp "$B/BepInEx/LogOutput.log" "$OUT/B.log"
cp "$B/jazzpunk_Data/output_log.txt" "$OUT/B_unity.log" 2>/dev/null
python -I "$H/check_late_join.py" "$OUT"
