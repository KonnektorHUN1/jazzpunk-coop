"""Checks an interact_test.sh run.
For every object A used: did it change on A (effect), did B resolve and apply it, and does B's final
fingerprint equal A's? Prints a per-object table, then PASS/FAIL lines and a summary (exit 1 on FAIL)."""
import os
import sys

out = sys.argv[1]


def read(name):
    p = os.path.join(out, name)
    return open(p).read().splitlines() if os.path.exists(p) else []


def sigs(lines):
    d = {}
    for ln in lines:
        if ln.startswith("SIG "):
            parts = ln[4:].split("\t")
            if len(parts) == 3:
                d[parts[0]] = (parts[1], parts[2])
    return d


def stats(lines):
    for ln in lines:
        if ln.startswith("STATS "):
            return dict(kv.split("=") for kv in ln[6:].split())
    return {}


A, B = read("A.txt"), read("B.txt")
sa, sb = sigs(A), sigs(B)
acts = [ln for ln in A if ln.startswith("ACT ")]
st_a, st_b = stats(A), stats(B)

rows = []
for oid, (a_before, a_after) in sa.items():
    changed_a = a_before != a_after
    if oid in sb:
        b_before, b_after = sb[oid]
        rows.append((oid, changed_a, True, b_before != b_after, a_after == b_after, a_before == b_before))
    else:
        rows.append((oid, changed_a, False, False, False, False))

print("%-70s %-9s %-8s %-9s %-6s %s" % ("object", "changedA", "onB", "changedB", "B==A", "sameBefore"))
for r in rows:
    print("%-70s %-9s %-8s %-9s %-6s %s" % (r[0][-70:], r[1], r[2], r[3], r[4], r[5]))

# Objects that already differed between the clients before the interaction are ambient animation running on
# separate clocks (clients load the level at different times); they say nothing about interaction sync.
ambient = [r for r in rows if r[1] and r[2] and not r[5]]
print("ambient (differed before use, excluded): %d" % len(ambient))
eff = [r for r in rows if r[1] and (not r[2] or r[5])]
matched = [r for r in eff if r[4]]
results = []


def check(name, ok, detail=""):
    results.append(ok)
    print(("PASS " if ok else "FAIL ") + name + (" :: " + detail if detail else ""))


check("A used objects", len(acts) > 0, "%d ACT lines" % len(acts))
check("B received every interaction", st_b.get("received") == st_a.get("sent") and int(st_a.get("sent", 0)) > 0,
      "sent=%s received=%s" % (st_a.get("sent"), st_b.get("received")))
check("B resolved every object id", st_b.get("unresolved") == "0", "unresolved=%s" % st_b.get("unresolved"))
check("some interactions had a visible effect on A", len(eff) > 0, "%d of %d" % (len(eff), len(rows)))
ratio = len(matched) / len(eff) if eff else 0
check("B's state matches A for objects that changed (>= 80%)", ratio >= 0.8,
      "%d/%d = %.0f%% (noReplay=%s)" % (len(matched), len(eff), ratio * 100, st_b.get("noReplay")))
print("SUMMARY %d/%d passed" % (sum(results), len(results)))
sys.exit(0 if all(results) else 1)
