#!/bin/sh
# Two-client interaction sync test (loopback). A hosts <level>, B joins; once B is in, A uses up to <n> "world"
# objects through the co-op hook; both then fingerprint every used object and the checker compares them.
# usage: sh interact_test.sh [level] [n] [outdir] [extra args for B, e.g. -coopNoReplay]
L=${1:-Russian_Consolate_D_01}; N=${2:-15}
H=$(cd "$(dirname "$0")" && pwd)
OUT=$H/${3:-out-interact}
BEXTRA=$4
A=$(cd "$H/../test-install/windows" && pwd)
B=$(cd "$H/../test-install-b/windows" && pwd)
PORT=27960
WIN="-screen-fullscreen 0 -screen-width 800 -screen-height 450"
ACT_AT=30
QUIT_A=$((ACT_AT + N * 3 + 20)); QUIT_B=$((QUIT_A - 5))
mkdir -p "$OUT"; rm -f "$OUT"/*.txt "$OUT"/*.log
taskkill //F //IM jazzpunk.exe >/dev/null 2>&1

cd "$A" && rm -f BepInEx/LogOutput.log
./jazzpunk.exe $WIN -coopHost $PORT -coopBind 127.0.0.1 -coopName Alice -probeLevel "$L" \
  -botInteract $ACT_AT $N -botReport "$OUT/A.txt" -botQuitAfter $QUIT_A >/dev/null 2>&1 &
sleep 8
cd "$B" && rm -f BepInEx/LogOutput.log
./jazzpunk.exe $WIN -coopJoin 127.0.0.1:$PORT -coopName Bob $BEXTRA \
  -botReport "$OUT/B.txt" -botQuitAfter $QUIT_B >/dev/null 2>&1 &

i=0
while [ $i -lt $((QUIT_A + 90)) ]; do
  sleep 3; i=$((i+3))
  tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' || break
done
tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' && { echo "TIMEOUT: killing clients"; taskkill //F //IM jazzpunk.exe >/dev/null 2>&1; }
sleep 1
cp "$A/BepInEx/LogOutput.log" "$OUT/A.log" 2>/dev/null
cp "$B/BepInEx/LogOutput.log" "$OUT/B.log" 2>/dev/null
python -I "$H/check_interactions.py" "$OUT"
