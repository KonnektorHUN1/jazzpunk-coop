"""Checks a two_clients.sh run. Prints one PASS/FAIL line per check and a summary; exit code 1 on any FAIL."""
import os
import re
import sys

out, level = sys.argv[1], sys.argv[2]
TOL = 0.5  # metres between a player's real position and where the other client draws them


def read(name):
    p = os.path.join(out, name)
    return open(p).read().splitlines() if os.path.exists(p) else []


def vec(s):
    return tuple(float(x) for x in s.split(","))


def dist(a, b):
    return sum((x - y) ** 2 for x, y in zip(a, b)) ** 0.5


def ticks(lines):
    res = []
    for ln in lines:
        if not ln.startswith("T "):
            continue
        m = re.match(r"T (\S+) level=(\S+) id=(-?\d+) pos=(\S+) yaw=(\S+)", ln)
        t = {"t": float(m.group(1)), "level": m.group(2), "id": int(m.group(3)), "pos": vec(m.group(4)), "puppets": {}}
        for pm in re.finditer(r"puppet id=(\d+) kind=(\S+) active=(\S+) shown=(\S+) yaw=(\S+)", ln):
            t["puppets"][int(pm.group(1))] = {"kind": pm.group(2), "active": pm.group(3) == "True", "pos": vec(pm.group(4))}
        res.append(t)
    return res


A, B = read("A.txt"), read("B.txt")
ta, tb = ticks(A), ticks(B)
results = []


def check(name, ok, detail=""):
    results.append(ok)
    print(("PASS " if ok else "FAIL ") + name + (" :: " + detail if detail else ""))


check("A reached level", any(t["level"] == level for t in ta), level)
check("B followed host into level", any(t["level"] == level for t in tb), "B levels: " + ",".join(sorted({t["level"] for t in tb})))
check("B got a client id", any(t["id"] >= 1 for t in tb))
walk = [l for l in A if l.startswith("WALK done")]
check("A walked the square", bool(walk), walk[0] if walk else "")

# After A's walk: compare A's real position with A's puppet on B, at the end of the run (both standing still).
if ta and tb:
    a_last = ta[-1]
    b_with_a = [t for t in tb if 0 in t["puppets"]]
    if b_with_a:
        bp = b_with_a[-1]["puppets"][0]
        d = dist(a_last["pos"], bp["pos"])
        check("B sees A's puppet", bp["active"], "kind=" + bp["kind"])
        check("A's puppet on B uses the black human model", bp["kind"] in ("harvested", "cached"), bp["kind"])
        check("A's puppet within %.1f m of A" % TOL, d <= TOL, "d=%.3f A=%s shown=%s" % (d, a_last["pos"], bp["pos"]))
    else:
        check("B sees A's puppet", False, "no puppet id 0 in B report")
    # B's position as seen by A (B never moves).
    b_last = tb[-1]
    a_with_b = [t for t in ta if b_last["id"] in t["puppets"]]
    if a_with_b:
        ap = a_with_b[-1]["puppets"][b_last["id"]]
        d = dist(b_last["pos"], ap["pos"])
        check("A sees B's puppet within %.1f m" % TOL, ap["active"] and d <= TOL, "d=%.3f kind=%s" % (d, ap["kind"]))
    else:
        check("A sees B's puppet", False, "no puppet for B in A report")
    # Movement actually seen: A's puppet on B moved at least 3 m over the run.
    pos = [t["puppets"][0]["pos"] for t in tb if 0 in t["puppets"]]
    span = max((dist(p, q) for p in pos for q in pos), default=0.0)
    check("B saw A move (>3 m span)", span > 3.0, "span=%.2f" % span)
else:
    check("both reports present", False, "A=%d B=%d lines" % (len(A), len(B)))

for shot in ("shotA.png", "shotB.png"):
    p = os.path.join(out, shot)
    check(shot + " written", os.path.exists(p) and os.path.getsize(p) > 1000)

print("SUMMARY %d/%d passed" % (sum(results), len(results)))
sys.exit(0 if all(results) else 1)
