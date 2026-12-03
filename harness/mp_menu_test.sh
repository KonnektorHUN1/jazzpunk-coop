#!/bin/sh
# Multiplayer entry in the game's own main menu, IP path, Steam off. A: Multiplayer > Host Game, then a level loads.
# B: Multiplayer > Join by IP > address/port > Connect; must follow A. Presence checks + menu screenshots.
L=${1:-Russian_Consolate_D_01}
H=$(cd "$(dirname "$0")" && pwd); OUT=$H/${2:-out-mpmenu}
A=$(cd "$H/../test-install/windows" && pwd); B=$(cd "$H/../test-install-b/windows" && pwd)
WIN="-screen-fullscreen 0 -screen-width 800 -screen-height 450"
mkdir -p "$OUT"; rm -f "$OUT"/*.txt "$OUT"/*.log "$OUT"/*.png
taskkill //F //IM jazzpunk.exe >/dev/null 2>&1
cd "$A" && rm -f BepInEx/LogOutput.log
./jazzpunk.exe $WIN -coopNoSteam -coopName Alice -botMP "Multiplayer|Host Game" -botMPShot 0 "$OUT/menu_title.png" \
  -probeLevel "$L" -probeDelay 9 -botWalk 12 -botReport "$OUT/A.txt" -botShot 26 "$OUT/shotA.png" -botQuitAfter 34 >/dev/null 2>&1 &
sleep 7
cp "$A/BepInEx/LogOutput.log" "$OUT/A_early.log" 2>/dev/null
sleep 1
. "$H/launch_b.sh" "$B" "$OUT" $WIN -coopNoSteam -coopName Bob -botMP "Multiplayer|Join by IP|@addr=127.0.0.1|@port=27960|Connect" \
  -botMPShot 4 "$OUT/menu_join.png" -botReport "$OUT/B.txt" -botShot 22 "$OUT/shotB.png" -botQuitAfter 30
i=0; while [ $i -lt 180 ]; do sleep 3; i=$((i+3)); tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' || break; done
tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' && { echo "TIMEOUT"; taskkill //F //IM jazzpunk.exe >/dev/null 2>&1; }
sleep 1
cp "$A/BepInEx/LogOutput.log" "$OUT/A.log"; cp "$B/BepInEx/LogOutput.log" "$OUT/B.log"
grep -h -E 'MPBOT|COOP (hosting|joining|steam)' "$OUT/A.log" "$OUT/B.log"
python -I "$H/check_two_clients.py" "$OUT" "$L"
