#!/bin/sh
# Host loads a save mid-session: B joins early (fresh snapshot), A makes story changes, saves, then loads that
# save; the host must resend its state and B must match it. Control: B with -coopNoSnapshot.
# usage: sh host_load_test.sh [level] [outdir] [extra args for B]
L=${1:-Russian_Consolate_D_01}
H=$(cd "$(dirname "$0")" && pwd); OUT=$H/${2:-out-hostload}; BEXTRA=$3
A=$(cd "$H/../test-install/windows" && pwd); B=$(cd "$H/../test-install-b/windows" && pwd)
WIN="-screen-fullscreen 0 -screen-width 800 -screen-height 450"
mkdir -p "$OUT"; rm -f "$OUT"/*.txt "$OUT"/*.log
taskkill //F //IM jazzpunk.exe >/dev/null 2>&1
cd "$A" && rm -f BepInEx/LogOutput.log
./jazzpunk.exe $WIN -coopHost 27960 -coopBind 127.0.0.1 -coopName Alice -probeLevel "$L" \
  -botStory 25 10 -botGameSave 62 -botGameLoad 68 -botReport "$OUT/A.txt" -botQuitAfter 140 >/dev/null 2>&1 &
sleep 8
. "$H/launch_b.sh" "$B" "$OUT" $WIN -coopJoin 127.0.0.1:27960 -coopName Bob $BEXTRA \
  -botSaveCmp 6 -botSaveCmpN 2 -botReport "$OUT/B.txt" -botQuitAfter 120
i=0; while [ $i -lt 260 ]; do sleep 3; i=$((i+3)); tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' || break; done
tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' && { echo "TIMEOUT"; taskkill //F //IM jazzpunk.exe >/dev/null 2>&1; }
sleep 1
cp "$A/BepInEx/LogOutput.log" "$OUT/A.log"; cp "$B/BepInEx/LogOutput.log" "$OUT/B.log"
cp "$B/jazzpunk_Data/output_log.txt" "$OUT/B_unity.log" 2>/dev/null
grep -h -E 'GAMESAVE|GAMELOAD' "$OUT/A.txt"
grep -h -E 'snapshot [0-9]+ (sent|received)|applied in place' "$OUT/A.log" "$OUT/B.log"
python -I "$H/check_late_join.py" "$OUT"
