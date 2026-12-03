#!/bin/sh
# Player list on the Multiplayer page (Steam off, so names come from -coopName). A hosts from the menu, B joins by
# IP from the menu; in the level both open the pause menu > Multiplayer and screenshot the page.
L=${1:-Russian_Consolate_D_01}
H=$(cd "$(dirname "$0")" && pwd); OUT=$H/${2:-out-names}
A=$(cd "$H/../test-install/windows" && pwd); B=$(cd "$H/../test-install-b/windows" && pwd)
WIN="-screen-fullscreen 0 -screen-width 800 -screen-height 450"
mkdir -p "$OUT"; rm -f "$OUT"/*.txt "$OUT"/*.log "$OUT"/*.png
taskkill //F //IM jazzpunk.exe >/dev/null 2>&1
cd "$A" && rm -f BepInEx/LogOutput.log
./jazzpunk.exe $WIN -coopNoSteam -coopName Alice -botMP "Multiplayer|Host Game|Back|@wait=25|@toggle|@wait=2|Multiplayer" \
  -botMPShot 7 "$OUT/names_host.png" -probeLevel "$L" -probeDelay 9 -botReport "$OUT/A.txt" -botQuitAfter 40 >/dev/null 2>&1 &
sleep 8
. "$H/launch_b.sh" "$B" "$OUT" $WIN -coopNoSteam -coopName Bob \
  -botMP "Multiplayer|Join by IP|@addr=127.0.0.1|@port=27960|Connect|@wait=14|@toggle|@wait=2|Multiplayer" \
  -botMPShot 9 "$OUT/names_client.png" -botReport "$OUT/B.txt" -botQuitAfter 30
i=0; while [ $i -lt 180 ]; do sleep 3; i=$((i+3)); tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' || break; done
tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' && { echo "TIMEOUT"; taskkill //F //IM jazzpunk.exe >/dev/null 2>&1; }
sleep 1
cp "$A/BepInEx/LogOutput.log" "$OUT/A.log"; cp "$B/BepInEx/LogOutput.log" "$OUT/B.log"
grep -h -E "MPBOT (select 'Multiplayer'|screenshot)" "$OUT/A.log" "$OUT/B.log"
