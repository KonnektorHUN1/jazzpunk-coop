#!/bin/sh
# usage: sh run_level.sh <sceneName> [gameWindowsDir] [timeoutSec]
L=$1; G=${2:-../test-install/windows}; T=${3:-120}
cd "$G" || exit 2
rm -f BepInEx/LogOutput.log "BepInEx/probe/$L.txt"
./jazzpunk.exe -probeLevel "$L" -probeDump -probeQuit >/dev/null 2>&1 &
i=0
while [ $i -lt $T ]; do
  sleep 2; i=$((i+2))
  tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' || break
done
if tasklist 2>/dev/null | grep -qi '^jazzpunk.exe'; then taskkill //F //IM jazzpunk.exe >/dev/null 2>&1; echo "RESULT $L: TIMEOUT"; fi
grep -E 'PROBE timeout|Exception' BepInEx/LogOutput.log | head -3
sleep 1
[ -s "BepInEx/probe/$L.txt" ] && echo "RESULT $L: OK" || echo "RESULT $L: FAIL"
