#!/bin/sh
# Config + menu path, no -coop arguments: A hosts from jazzpunk.coop.cfg (Mode=Host, port 27961);
# B starts with Mode=Off and joins by pressing Join in the in-game menu (bot). Then the presence checks run.
L=${1:-Russian_Consolate_D_01}
H=$(cd "$(dirname "$0")" && pwd); OUT=$H/${2:-out-config}
A=$(cd "$H/../test-install/windows" && pwd); B=$(cd "$H/../test-install-b/windows" && pwd)
WIN="-screen-fullscreen 0 -screen-width 800 -screen-height 450"
mkdir -p "$OUT"; rm -f "$OUT"/*.txt "$OUT"/*.log "$OUT"/*.png
cfg() { printf '[Network]\nMode = %s\nHostAddress = %s\nPort = %s\nBind = %s\n\n[Player]\nName = %s\n\n[UI]\nMenuKey = F8\n' "$2" "$3" "$6" "$4" "$5" > "$1/BepInEx/config/jazzpunk.coop.cfg"; }
cfg "$A" Host "" 127.0.0.1 Alice 27961
cfg "$B" Off 127.0.0.1 "" Bob 27961
taskkill //F //IM jazzpunk.exe >/dev/null 2>&1
cd "$A" && rm -f BepInEx/LogOutput.log
./jazzpunk.exe $WIN -probeLevel "$L" -botWalk 12 -botReport "$OUT/A.txt" -botShot 26 "$OUT/shotA.png" -botQuitAfter 34 >/dev/null 2>&1 &
sleep 8
. "$H/launch_b.sh" "$B" "$OUT" $WIN -botMenuShot 2 "$OUT/menuB.png" -botMenuJoin 5 -botReport "$OUT/B.txt" -botShot 22 "$OUT/shotB.png" -botQuitAfter 30
i=0; while [ $i -lt 180 ]; do sleep 3; i=$((i+3)); tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' || break; done
tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' && { echo "TIMEOUT"; taskkill //F //IM jazzpunk.exe >/dev/null 2>&1; }
sleep 1
cp "$A/BepInEx/LogOutput.log" "$OUT/A.log"; cp "$B/BepInEx/LogOutput.log" "$OUT/B.log"
grep -h -E 'COOP (hosting|joining|bot pressed|off at start)' "$OUT/A.log" "$OUT/B.log"
grep -E '^(Mode|HostAddress|Port|Name) =' "$B/BepInEx/config/jazzpunk.coop.cfg" | tr '\n' ' '; echo
python -I "$H/check_two_clients.py" "$OUT" "$L"
# leave both copies with co-op off by default; tests pass -coop* arguments
cfg "$A" Off "" "" Alice 27960; cfg "$B" Off "" "" Bob 27960
