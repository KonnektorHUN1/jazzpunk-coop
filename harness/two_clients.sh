#!/bin/sh
# Two-client co-op test on one PC (loopback only, no firewall prompt).
# A hosts and loads <level>, B joins and must follow. A walks a 4 m square; both report what they see.
# usage: sh two_clients.sh [level] [outdir]
L=${1:-Russian_Consolate_D_01}
H=$(cd "$(dirname "$0")" && pwd)
OUT=$(cd "$(dirname "$0")" && pwd)/${2:-out}
A=$(cd "$(dirname "$0")/../test-install/windows" && pwd)
B=$(cd "$(dirname "$0")/../test-install-b/windows" && pwd)
PORT=27960
WIN="-screen-fullscreen 0 -screen-width 800 -screen-height 450"
mkdir -p "$OUT"; rm -f "$OUT"/*.txt "$OUT"/*.png
taskkill //F //IM jazzpunk.exe >/dev/null 2>&1

cd "$A" && rm -f BepInEx/LogOutput.log
./jazzpunk.exe $WIN -coopHost $PORT -coopBind 127.0.0.1 -coopName Alice -probeLevel "$L" \
  -botWalk 12 -botReport "$OUT/A.txt" -botShot 26 "$OUT/shotA.png" -botQuitAfter 34 >/dev/null 2>&1 &
sleep 8
cd "$B" && rm -f BepInEx/LogOutput.log
./jazzpunk.exe $WIN -coopJoin 127.0.0.1:$PORT -coopName Bob \
  -botReport "$OUT/B.txt" -botShot 22 "$OUT/shotB.png" -botQuitAfter 30 >/dev/null 2>&1 &

i=0
while [ $i -lt 180 ]; do
  sleep 3; i=$((i+3))
  tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' || break
done
tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' && { echo "TIMEOUT: killing clients"; taskkill //F //IM jazzpunk.exe >/dev/null 2>&1; }
sleep 1
cp "$A/BepInEx/LogOutput.log" "$OUT/A.log" 2>/dev/null
cp "$B/BepInEx/LogOutput.log" "$OUT/B.log" 2>/dev/null
python -I "$H/check_two_clients.py" "$OUT" "$L"
