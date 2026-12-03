"""Checks a late_join_test.sh run: does the late joiner's save state equal the host's?
Player-specific keys (position, held items, timestamp) are excluded from the comparison."""
import math
import os
import re
import sys

out = sys.argv[1]
PLAYER_KEYS = {"myPos", "myAngles", "myPar", "MainCamChildren", "activeItemStr", "itemManagerDisabled", "gameTimestamp"}


def read(n):
    p = os.path.join(out, n)
    return open(p, encoding="utf-8", errors="replace").read().splitlines() if os.path.exists(p) else []


def save(lines, tag="SAVE "):
    d = {}
    for ln in lines:
        if ln.startswith(tag):
            k, _, v = ln[len(tag):].partition("=")
            d[k] = v
    end = [ln for ln in lines if ln.startswith("SAVEEND")]
    return d, (end[0] if end else None)


A, B = read("A.txt"), read("B.txt")
blog = "\n".join(read("B.log"))
sa, enda = save(A)
sb, endb = save(B)
story = [l for l in A if l.startswith("STORY ")]
res = []


def check(n, ok, d=""):
    res.append(ok)
    print(("PASS " if ok else "FAIL ") + n + (" :: " + d if d else ""))


check("A used saveable objects", len(story) > 0, "%d STORY lines" % len(story))
check("B joined and dumped its save state", endb is not None, endb or "no SAVEEND in B")
check("A dumped its save state", enda is not None, enda or "")
nosnap = "noSnapshot=True" in (endb or "")
if not nosnap:
    check("B applied the host snapshot", bool(endb) and re.search(r"snapshotsApplied=[1-9]", endb) is not None)
    check("B kept its own inventory", "kept own inventory" in blog)
sa2, _ = save(A, "SAVE2 ")
sb2, _ = save(B, "SAVE2 ")
ambient = {k for k in sa if sa2 and sa.get(k) != sa2.get(k)} | {k for k in sb if sb2 and sb.get(k) != sb2.get(k)}
loaded = set()
for ln in B:
    if ln.startswith("LOADEDKEYS "):
        loaded |= set(ln[11:].split(","))
allkeys = (set(sa) | set(sb)) - PLAYER_KEYS
not_loaded = sorted(k for k in allkeys if loaded and k not in loaded)
print("keys saved: %d, read back by the game's own Load: %d, ambient (changed between two dumps 3 s apart): %d" % (len(allkeys), len(allkeys & loaded), len(ambient & allkeys)))
if not_loaded:
    print("   saved but never read back by vanilla Load (not compared): " + ", ".join(not_loaded))
keys = (allkeys & loaded if loaded else allkeys) - ambient
diff = sorted(k for k in keys if sa.get(k) != sb.get(k))
for k in diff[:25]:
    print("   diff %s: A=%s B=%s" % (k, sa.get(k), sb.get(k)))
check("story keys compared", len(keys) > 0, "%d keys" % len(keys))
if nosnap:
    check("control (no snapshot): B differs from A", len(diff) > 0, "%d differing keys" % len(diff))
else:
    check("B's save state equals A's", len(diff) == 0, "%d differing keys of %d" % (len(diff), len(keys)))

# B should stand next to, not inside, the host.
last = None
for ln in B:
    m = re.match(r"T \S+ level=\S+ id=\d+ pos=(\S+) .*remote id=0 level=\S+ pos=(\S+)", ln)
    if m:
        last = m
if last and not nosnap:
    a = [float(x) for x in last.group(2).split(",")]
    b = [float(x) for x in last.group(1).split(",")]
    d = math.hypot(a[0] - b[0], a[2] - b[2])
    check("B not standing inside A (>= 1 m apart)", d >= 1.0, "%.2f m" % d)
print("SUMMARY %d/%d passed" % (sum(res), len(res)))
sys.exit(0 if all(res) else 1)
