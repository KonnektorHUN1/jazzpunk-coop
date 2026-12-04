"""Checks a story_sync_test.sh run: did story progress made by the client (B) reach the host (A)?
Compares the keys both games would save, minus player keys and ambient keys (changed between two dumps
3 s apart), restricted to keys the game's own Load reads back (recorded while B applied the join snapshot)."""
import os
import re
import sys

out = sys.argv[1]
# Game bugs, not sync: VaseController.Save writes a string that Load reads back as an array, so every
# save/load cycle (the join snapshot included) grows it by one "SA:" entry.
VANILLA_QUIRKS = {"sushVaseHitArr"}
PLAYER_KEYS = {"myPos", "myAngles", "myPar", "MainCamChildren", "activeItemStr", "itemManagerDisabled", "gameTimestamp", "savedLevelStr"}


def read(n):
    p = os.path.join(out, n)
    return open(p, encoding="utf-8", errors="replace").read().splitlines() if os.path.exists(p) else []


def save(lines, tag="SAVE "):
    d = {}
    for ln in lines:
        if ln.startswith(tag):
            k, _, v = ln[len(tag):].partition("=")
            d[k] = v
    return d


def end(lines):
    e = [ln for ln in lines if ln.startswith("SAVEEND")]
    return e[0] if e else ""


A, B = read("A.txt"), read("B.txt")
res = []


def check(n, ok, d=""):
    res.append(ok)
    print(("PASS " if ok else "FAIL ") + n + (" :: " + d if d else ""))


enda, endb = end(A), end(B)
control = "noStory=True" in endb
story = [l for l in B if l.startswith("STORY ")]
check("B (client) used saveable objects", len(story) > 0, "%d STORY lines" % len(story))
check("both dumped their save state", bool(enda) and bool(endb), "A: %s | B: %s" % (enda[:60], endb[:60]))
for side, lines in (("A", A), ("B", B)):
    for ln in lines:
        if ln.startswith("STORYSYNC "):
            print("   %s %s" % (side, ln[10:][:220]))

sa, sb = save(A), save(B)
sa2, sb2 = save(A, "SAVE2 "), save(B, "SAVE2 ")
ambient = {k for k in sa if sa2 and sa.get(k) != sa2.get(k)} | {k for k in sb if sb2 and sb.get(k) != sb2.get(k)}
loaded = set()
for ln in B:
    if ln.startswith("LOADEDKEYS "):
        loaded |= set(ln[11:].split(","))
private = set()
for ln in A + B:
    if ln.startswith("PRIVATEKEYS "):
        private |= set(k for k in ln[12:].split(",") if k)
noload = set()
for ln in A:
    m = re.match(r"STORYSYNC story applied from \d+: (.*) -> Load\(\) on nothing", ln)
    if m:
        noload |= set(kv.split("=")[0] for kv in m.group(1).split(", "))
if private:
    print("private player state (not compared): " + ", ".join(sorted(private & (set(sa) | set(sb)))))
if noload:
    print("sent and received, but no Load() in the game reads them back (vanilla save/load loses them too): " + ", ".join(sorted(noload)))
keys = ((set(sa) & set(sb)) - PLAYER_KEYS - ambient - private - noload - VANILLA_QUIRKS)
if loaded:
    keys &= loaded
diff = sorted(k for k in keys if sa.get(k) != sb.get(k))
print("compared %d story keys (read back by Load, not ambient); ambient excluded: %d" % (len(keys), len(ambient)))
for k in diff[:25]:
    print("   diff %s: A=%s B=%s" % (k, sa.get(k), sb.get(k)))
check("story keys compared", len(keys) > 0, "%d keys" % len(keys))
if control:
    check("control (-coopNoStory): host differs from client", len(diff) > 0, "%d differing keys" % len(diff))
else:
    m = re.search(r"storySent=(\d+)", endb)
    check("B sent story changes", bool(m) and int(m.group(1)) > 0, endb[endb.find("storySent"):])
    m = re.search(r"storyApplied=(\d+)/(\d+)", enda)
    check("A applied B's story changes", bool(m) and int(m.group(1)) > 0, enda[enda.find("storySent"):])
    check("host's story state equals client's", len(diff) == 0, "%d differing keys of %d" % (len(diff), len(keys)))
print("SUMMARY %d/%d passed" % (sum(res), len(res)))
sys.exit(0 if all(res) else 1)
