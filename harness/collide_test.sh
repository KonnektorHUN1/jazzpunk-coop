#!/bin/sh
# Players can't stand inside each other (loopback). A hosts and stands still; B joins, then teleports exactly
# onto A's position; push-apart must move B out to >= ~0.6 m within a couple of seconds.
# usage: sh collide_test.sh [level] [outdir]
L=${1:-Russian_Consolate_D_01}
H=$(cd "$(dirname "$0")" && pwd); OUT=$H/${2:-out-collide}
A=$(cd "$H/../test-install/windows" && pwd); B=$(cd "$H/../test-install-b/windows" && pwd)
WIN="-screen-fullscreen 0 -screen-width 800 -screen-height 450"
mkdir -p "$OUT"; rm -f "$OUT"/*.txt "$OUT"/*.log
taskkill //F //IM jazzpunk.exe >/dev/null 2>&1
cd "$A" && rm -f BepInEx/LogOutput.log
./jazzpunk.exe $WIN -coopHost 27960 -coopBind 127.0.0.1 -coopName Alice -probeLevel "$L" -botReport "$OUT/A.txt" -botQuitAfter 50 >/dev/null 2>&1 &
sleep 8
. "$H/launch_b.sh" "$B" "$OUT" $WIN -coopJoin 127.0.0.1:27960 -coopName Bob -botStepInto 15 -botReport "$OUT/B.txt" -botQuitAfter 25
i=0; while [ $i -lt 120 ]; do sleep 3; i=$((i+3)); tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' || break; done
tasklist 2>/dev/null | grep -qi '^jazzpunk.exe' && { echo "TIMEOUT"; taskkill //F //IM jazzpunk.exe >/dev/null 2>&1; }
cp "$A/BepInEx/LogOutput.log" "$OUT/A.log"; cp "$B/BepInEx/LogOutput.log" "$OUT/B.log"
python -I - "$OUT" <<'PY'
import re, sys, math, os
B = open(os.path.join(sys.argv[1], "B.txt"), encoding="utf-8", errors="replace").read().splitlines()
step = [i for i, l in enumerate(B) if l.startswith("STEPINTO")]
res = []
def check(n, ok, d=""):
    res.append(ok); print(("PASS " if ok else "FAIL ") + n + (" :: " + d if d else ""))
check("B stepped onto A", bool(step), B[step[0]] if step else "no STEPINTO line")
ds = []
for l in B[step[0]:] if step else []:
    m = re.match(r"T (\S+) level=\S+ id=\d+ pos=(\S+) .*remote id=0 level=\S+ pos=(\S+)", l)
    if m:
        b = [float(x) for x in m.group(2).split(",")]; a = [float(x) for x in m.group(3).split(",")]
        ds.append(math.hypot(a[0] - b[0], a[2] - b[2]))
print("distances after step: " + " ".join("%.2f" % d for d in ds))
check("B pushed out of A (>= 0.55 m)", len(ds) >= 2 and ds[-1] >= 0.55, "%.2f m" % ds[-1] if ds else "no ticks")
check("push is gentle (B moved < 1.5 m)", len(ds) >= 1 and ds[-1] < 1.5, "%.2f m" % ds[-1] if ds else "")
print("SUMMARY %d/%d passed" % (sum(res), len(res)))
PY
