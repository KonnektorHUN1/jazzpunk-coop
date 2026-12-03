#!/bin/sh
# Steam path with FAKE Steam (UDP on localhost, fake SteamIDs 1001/1002; no Steam account involved).
# A: Multiplayer > Host Game (fake lobby), level, story actions. B launched like an accepted invite (-steamjoin 1001),
# joins over the P2P path, gets the snapshot. Then A is killed: B must notice within the 20 s timeout.
L=${1:-Russian_Consolate_D_01}
H=$(cd "$(dirname "$0")" && pwd); OUT=$H/${2:-out-steamfake}
A=$(cd "$H/../test-install/windows" && pwd); B=$(cd "$H/../test-install-b/windows" && pwd)
WIN="-screen-fullscreen 0 -screen-width 800 -screen-height 450"
mkdir -p "$OUT"; rm -f "$OUT"/*.txt "$OUT"/*.log
taskkill //F //IM jazzpunk.exe >/dev/null 2>&1
cd "$A" && rm -f BepInEx/LogOutput.log
./jazzpunk.exe $WIN -coopFakeSteam 1 -coopName Alice -botMP "Multiplayer|Host Game" -probeLevel "$L" -probeDelay 9 \
  -botStory 15 6 -botReport "$OUT/A.txt" -botQuitAfter 300 >/dev/null 2>&1 &
sleep 50
. "$H/launch_b.sh" "$B" "$OUT" $WIN -coopFakeSteam 2 -steamjoin 1001 -coopName Bob -botSaveCmp 6 -botReport "$OUT/B.txt" -botQuitAfter 200
i=0; while [ $i -lt 120 ]; do sleep 3; i=$((i+3)); grep -q SAVE2END "$OUT/B.txt" 2>/dev/null && break; done
echo "killing host to test the timeout"
powershell -NoProfile -Command "Get-Process jazzpunk | Where-Object { \$_.Path -like '*test-install\windows\jazzpunk.exe' } | Stop-Process -Force"
i=0; while [ $i -lt 40 ]; do sleep 2; i=$((i+2)); grep -q 'lost connection to host' "$B/BepInEx/LogOutput.log" 2>/dev/null && break; done
echo "B noticed after ~${i}s"
taskkill //F //IM jazzpunk.exe >/dev/null 2>&1; sleep 1
cp "$A/BepInEx/LogOutput.log" "$OUT/A.log"; cp "$B/BepInEx/LogOutput.log" "$OUT/B.log"
grep -h -E 'COOP (steam|joining Steam|player [0-9]+ \(|snapshot [0-9]+ (sent|received)|peer|lost)' "$OUT/A.log" "$OUT/B.log"
python -I "$H/check_late_join.py" "$OUT"
grep -q 'lost connection to host' "$OUT/B.log" && echo "PASS B detected the host going away (steam timeout)" || echo "FAIL B never noticed the host was gone"
