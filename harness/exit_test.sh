#!/bin/sh
# Client-triggered level exit: A hosts <level>; B joins and fires the level's Trigger_Level.
# Expected: B does not leave alone; the host loads the target and B follows.
L=${1:-Subway_Station_D_01}
H=$(cd "$(dirname "$0")" && pwd); OUT=$H/${2:-out-exit}
A=$(cd "$H/../test-install/windows" && pwd); B=$(cd "$H/../test-install-b/windows" && pwd)
WIN="-screen-fullscreen 0 -screen-width 800 -screen-height 450"
mkdir -p "$OUT"; rm -f "$OUT"/*.txt "$OUT"/*.log
taskkill //F //IM jazzpunk.exe >/dev/null 2>&1
cd "$A" && rm -f BepInEx/LogOutput.log
./jazzpunk.exe $WIN -coopHost 27960 -coopBind 127.0.0.1 -coopName Alice -probeLevel "$L" -botReport "$OUT/A.txt" -botQuitAfter 70 >/dev/null 2>&1 &
sleep 8
cd "$B" && rm -f BepInEx/LogOutput.log
./jazzpunk.exe $WIN -coopJoin 127.0.0.1:27960 -coopName Bob -botExit 12 -botReport "$OUT/B.txt" -botQuitAfter 40 >/dev/null 2>&1 &
i=0; while [ $i -lt 200 ]; do sleep 3; i=$((i+3)); tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' || break; done
tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' && { echo "TIMEOUT"; taskkill //F //IM jazzpunk.exe >/dev/null 2>&1; }
sleep 1; cp "$A/BepInEx/LogOutput.log" "$OUT/A.log"; cp "$B/BepInEx/LogOutput.log" "$OUT/B.log"
python -I - "$OUT" "$L" <<'PY'
import sys, os
out, L = sys.argv[1], sys.argv[2]
A = open(os.path.join(out, "A.txt")).read().splitlines(); B = open(os.path.join(out, "B.txt")).read().splitlines()
la = [l.split()[1] for l in A if l.startswith("LEVEL ")]; lb = [l.split()[1] for l in B if l.startswith("LEVEL ")]
ex = [l for l in B if l.startswith("EXIT ")]
alog = open(os.path.join(out, "A.log")).read(); blog = open(os.path.join(out, "B.log")).read()
res = []
def check(n, ok, d=""):
    res.append(ok); print(("PASS " if ok else "FAIL ") + n + (" :: " + d if d else ""))
target = ex[0].split("-> ")[1] if ex and "->" in ex[0] else None
check("B fired a level exit", target is not None, ex[0] if ex else "")
check("B forwarded instead of leaving alone", "COOP client asked host to load " + str(target) in blog)
check("host loaded the target for B", "COOP host loads " + str(target) + " for player 1" in alog)
check("A ended in target", la[-1:] == [target], "A levels " + ",".join(la))
check("B ended in target", lb[-1:] == [target], "B levels " + ",".join(lb))
check("B never was in a level the host was not in", set(lb) <= set(la), "B=" + ",".join(lb))
print("SUMMARY %d/%d passed" % (sum(res), len(res)))
PY
